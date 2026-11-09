using System.Text.RegularExpressions;
using KhayaMap.Application.Interfaces.Services;
using Microsoft.Extensions.Logging;
using SkiaSharp;

namespace KhayaMap.Infrastructure.Storage;

public sealed record PublicImageStorageOptions(string RootPath)
{
    public const int MaximumBytes = 6 * 1024 * 1024;
    public int MaximumUploadBytes { get; init; } = MaximumBytes;
}

public sealed partial class LocalFileStorageService(PublicImageStorageOptions options,
    ILogger<LocalFileStorageService> logger) : IFileStorageService
{
    private static readonly SemaphoreSlim Decoders = new(2);
    [GeneratedRegex("\\A[a-f0-9]{32}\\.(?:jpg|jpeg|png|webp)\\z", RegexOptions.CultureInvariant)]
    private static partial Regex SafeKey();

    public async Task<string> SaveImageAsync(Stream content, string fileName, string contentType, CancellationToken cancellationToken)
    {
        var extension = Path.GetExtension(fileName).ToLowerInvariant();
        var expected = extension switch { ".jpg" or ".jpeg" => SKEncodedImageFormat.Jpeg, ".png" => SKEncodedImageFormat.Png,
            ".webp" => SKEncodedImageFormat.Webp, _ => (SKEncodedImageFormat?)null };
        var expectedMime = expected switch { SKEncodedImageFormat.Jpeg => "image/jpeg", SKEncodedImageFormat.Png => "image/png",
            SKEncodedImageFormat.Webp => "image/webp", _ => null };
        if (expected is null || contentType != expectedMime) throw new ListingOperationException(400, "Use a JPEG, PNG or WebP photo with a matching file type.");
        using var buffer = new MemoryStream();
        var chunk = new byte[65536];
        int read;
        while ((read = await content.ReadAsync(chunk, cancellationToken)) > 0)
        {
            if (buffer.Length + read > options.MaximumUploadBytes) throw new ListingOperationException(400, "This photo exceeds the upload size limit.");
            await buffer.WriteAsync(chunk.AsMemory(0, read), cancellationToken);
        }
        await Decoders.WaitAsync(cancellationToken);
        try
        {
            using var data = SKData.CreateCopy(buffer.ToArray());
            using var codec = SKCodec.Create(data);
            if (codec is null || codec.EncodedFormat != expected || codec.FrameCount > 1)
                throw new ListingOperationException(400, "The photo could not be decoded. Animated images are not supported.");
            var info = codec.Info;
            if (info.Width < 1 || info.Height < 1 || info.Width > 10000 || info.Height > 10000 || (long)info.Width * info.Height > 24000000)
                throw new ListingOperationException(400, "Use a photo up to 24 megapixels with each side at most 10,000 pixels.");
            using var decoded = new SKBitmap(new SKImageInfo(info.Width, info.Height, SKColorType.Bgra8888, SKAlphaType.Premul));
            if (codec.GetPixels(decoded.Info, decoded.GetPixels()) != SKCodecResult.Success)
                throw new ListingOperationException(400, "The photo is damaged or incomplete.");
            using var oriented = Orient(decoded, codec.EncodedOrigin);
            var full = Encode(oriented, 1920);
            var thumbnail = Encode(oriented, 480);
            var key = Guid.NewGuid().ToString("N") + ".jpg";
            EnsureOrdinaryDirectory(options.RootPath);
            Directory.CreateDirectory(options.RootPath);
            var thumbRoot = Path.Combine(options.RootPath, "thumbnails");
            EnsureOrdinaryDirectory(thumbRoot);
            Directory.CreateDirectory(thumbRoot);
            try
            {
                await WriteNewAsync(Path.Combine(options.RootPath, key), full, cancellationToken);
                await WriteNewAsync(Path.Combine(thumbRoot, key), thumbnail, cancellationToken);
                return key;
            }
            catch { await DeleteImageAsync(key, CancellationToken.None); throw; }
        }
        finally { Decoders.Release(); }
    }

    public Task<StoredPublicImage?> OpenThumbnailAsync(string storageKey, CancellationToken cancellationToken)
        => new LocalFileStorageService(options with { RootPath = Path.Combine(options.RootPath, "thumbnails") }, logger)
            .OpenPublicImageAsync(storageKey, cancellationToken);

    public Task DeleteImageAsync(string storageKey, CancellationToken cancellationToken)
    {
        if (!SafeKey().IsMatch(storageKey)) throw new ArgumentException("Invalid image storage key.", nameof(storageKey));
        foreach (var root in new[] { options.RootPath, Path.Combine(options.RootPath, "thumbnails") })
        {
            if (!Directory.Exists(root)) continue;
            EnsureOrdinaryDirectory(root);
            var path = Path.Combine(root, storageKey);
            if (File.Exists(path))
            {
                if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) throw new IOException("Image links are not supported.");
                File.Delete(path);
            }
        }
        return Task.CompletedTask;
    }

    private static void EnsureOrdinaryDirectory(string root)
    {
        // Check all existing ancestors so an upload root cannot redirect through a junction/symlink.
        for (var directory = new DirectoryInfo(root); directory is not null; directory = directory.Parent)
            if (directory.Exists && (directory.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Image storage links are not supported.");
    }

    private static async Task WriteNewAsync(string path, byte[] bytes, CancellationToken ct)
    {
        await using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, FileOptions.Asynchronous);
        await file.WriteAsync(bytes, ct);
    }

    private static byte[] Encode(SKBitmap source, int maximumEdge)
    {
        var scale = Math.Min(1d, (double)maximumEdge / Math.Max(source.Width, source.Height));
        using var target = new SKBitmap(Math.Max(1, (int)(source.Width * scale)), Math.Max(1, (int)(source.Height * scale)));
        using (var canvas = new SKCanvas(target))
        {
            canvas.Clear(SKColors.White);
            using var paint = new SKPaint { IsAntialias = true };
            using var image = SKImage.FromBitmap(source);
            canvas.DrawImage(image, new SKRect(0, 0, target.Width, target.Height), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear), paint);
        }
        using var output = SKImage.FromBitmap(target);
        using var encoded = output.Encode(SKEncodedImageFormat.Jpeg, 82);
        if (encoded is null || encoded.Size > PublicImageStorageOptions.MaximumBytes) throw new ListingOperationException(400, "The processed photo is too large.");
        return encoded.ToArray(); // Fresh pixel encoding: no EXIF/GPS/comments or original container bytes survive.
    }

    private static SKBitmap Orient(SKBitmap source, SKEncodedOrigin origin)
    {
        var swap = (int)origin >= 5;
        var result = new SKBitmap(swap ? source.Height : source.Width, swap ? source.Width : source.Height);
        var w = source.Width; var h = source.Height;
        var matrix = origin switch
        {
            SKEncodedOrigin.TopRight => new SKMatrix(-1, 0, w, 0, 1, 0, 0, 0, 1),
            SKEncodedOrigin.BottomRight => new SKMatrix(-1, 0, w, 0, -1, h, 0, 0, 1),
            SKEncodedOrigin.BottomLeft => new SKMatrix(1, 0, 0, 0, -1, h, 0, 0, 1),
            SKEncodedOrigin.LeftTop => new SKMatrix(0, 1, 0, 1, 0, 0, 0, 0, 1),
            SKEncodedOrigin.RightTop => new SKMatrix(0, -1, h, 1, 0, 0, 0, 0, 1),
            SKEncodedOrigin.RightBottom => new SKMatrix(0, -1, h, -1, 0, w, 0, 0, 1),
            SKEncodedOrigin.LeftBottom => new SKMatrix(0, 1, 0, -1, 0, w, 0, 0, 1),
            _ => SKMatrix.Identity
        };
        using var canvas = new SKCanvas(result);
        canvas.Clear(SKColors.White); canvas.SetMatrix(matrix); canvas.DrawBitmap(source, 0, 0);
        return result;
    }

    public async Task<StoredPublicImage?> OpenPublicImageAsync(string storageKey, CancellationToken cancellationToken)
    {
        // Flat generated keys only: no caller-selected paths, URL schemes, alternate streams, or document formats.
        if (!SafeKey().IsMatch(storageKey)) return null;
        var root = Path.GetFullPath(options.RootPath);
        var path = Path.GetFullPath(Path.Combine(root, storageKey));
        if (!path.StartsWith(Path.TrimEndingDirectorySeparator(root) + Path.DirectorySeparatorChar,
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)) return null;

        FileStream? stream = null;
        try
        {
            EnsureOrdinaryDirectory(root);
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) return null;
            stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
                4096, FileOptions.Asynchronous | FileOptions.SequentialScan);
            if (stream.Length < 12 || stream.Length > PublicImageStorageOptions.MaximumBytes) return null;
            var header = new byte[12];
            await stream.ReadExactlyAsync(header, cancellationToken);
            var extension = Path.GetExtension(storageKey);
            string? contentType = null;
            if (extension is ".jpg" or ".jpeg" && header[0] == 0xff && header[1] == 0xd8 && header[2] == 0xff)
                contentType = "image/jpeg";
            else if (extension == ".png" && header.AsSpan(0, 8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }))
                contentType = "image/png";
            else if (extension == ".webp" && header.AsSpan(0, 4).SequenceEqual("RIFF"u8) && header.AsSpan(8, 4).SequenceEqual("WEBP"u8))
                contentType = "image/webp";
            if (contentType is null) return null;
            stream.Position = 0;
            var result = new StoredPublicImage(stream, contentType);
            stream = null; // Ownership passes to the HTTP file result/caller.
            return result;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning("Public listing image could not be read ({ErrorType}).", exception.GetType().Name);
            return null;
        }
        finally
        {
            if (stream is not null) await stream.DisposeAsync();
        }
    }
}
