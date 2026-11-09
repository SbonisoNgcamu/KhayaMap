using System.Text;
using KhayaMap.Application.Interfaces.Services;
using KhayaMap.Infrastructure.Storage;
using Microsoft.Extensions.Logging.Abstractions;
using SkiaSharp;
using Xunit;

namespace KhayaMap.Tests.Unit;

public sealed class PhotoUploadTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "KhayaMap_Upload_Test_" + Guid.NewGuid().ToString("N"));
    private LocalFileStorageService Storage => new(new(root), NullLogger<LocalFileStorageService>.Instance);
    public static byte[] Photo(SKEncodedImageFormat format = SKEncodedImageFormat.Png, int width = 640, int height = 320)
    {
        using var bitmap = new SKBitmap(width, height);
        using (var canvas = new SKCanvas(bitmap)) { canvas.Clear(SKColors.Teal); }
        using var image = SKImage.FromBitmap(bitmap); using var data = image.Encode(format, 85); return data.ToArray();
    }

    [Theory]
    [InlineData(SKEncodedImageFormat.Jpeg, ".jpg", "image/jpeg")]
    [InlineData(SKEncodedImageFormat.Png, ".png", "image/png")]
    [InlineData(SKEncodedImageFormat.Webp, ".webp", "image/webp")]
    public async Task Real_images_are_reencoded_with_generated_keys_and_bounded_thumbnails(SKEncodedImageFormat format, string extension, string mime)
    {
        using var input = new MemoryStream(Photo(format, 2400, 1200));
        var key = await Storage.SaveImageAsync(input, "../../not-used" + extension, mime, default);
        Assert.Matches("^[a-f0-9]{32}\\.jpg$", key);
        var full = (await Storage.OpenPublicImageAsync(key, default))!;
        await using var fullStream = full.Content;
        using var decoded = SKBitmap.Decode(fullStream);
        Assert.Equal(1920, decoded.Width); Assert.Equal(960, decoded.Height); Assert.Equal("image/jpeg", full.ContentType);
        var thumb = (await Storage.OpenThumbnailAsync(key, default))!;
        await using var thumbStream = thumb.Content;
        using var small = SKBitmap.Decode(thumbStream);
        Assert.Equal(480, small.Width); Assert.Equal(240, small.Height);
    }

    [Fact]
    public async Task Exif_orientation_is_applied_and_metadata_and_trailing_content_are_removed()
    {
        var jpeg = Photo(SKEncodedImageFormat.Jpeg, 64, 32);
        // Minimal valid little-endian EXIF IFD with Orientation=6 (90 degrees clockwise).
        var exif = new byte[] { 69,120,105,102,0,0,73,73,42,0,8,0,0,0,1,0,18,1,3,0,1,0,0,0,6,0,0,0,0,0,0,0 };
        var marker = Encoding.ASCII.GetBytes("PRIVATE-GPS-DATA-AND-COMMENTS");
        using var encoded = new MemoryStream(); encoded.Write(jpeg.AsSpan(0, 2));
        encoded.Write(new byte[] { 255,225,0,(byte)(exif.Length+2) }); encoded.Write(exif);
        encoded.Write(new byte[] { 255,254,0,(byte)(marker.Length+2) }); encoded.Write(marker); encoded.Write(jpeg.AsSpan(2));
        encoded.Write(Encoding.ASCII.GetBytes("<script>trailing executable text</script>")); encoded.Position = 0;
        var key = await Storage.SaveImageAsync(encoded, "photo.jpg", "image/jpeg", default);
        var output = await File.ReadAllBytesAsync(Path.Combine(root, key));
        Assert.DoesNotContain("PRIVATE-GPS", Encoding.ASCII.GetString(output)); Assert.DoesNotContain("<script>", Encoding.ASCII.GetString(output));
        Assert.DoesNotContain("Exif", Encoding.ASCII.GetString(output));
        using var bitmap = SKBitmap.Decode(output); Assert.Equal(32, bitmap.Width); Assert.Equal(64, bitmap.Height);
    }

    [Theory]
    [InlineData("photo.png", "image/jpeg")]
    [InlineData("photo.exe", "image/png")]
    [InlineData("photo.jpg", "image/jpeg")]
    public async Task Mismatched_extension_mime_and_actual_content_are_rejected(string filename, string mime)
    {
        using var input = new MemoryStream(Photo());
        await Assert.ThrowsAsync<ListingOperationException>(() => Storage.SaveImageAsync(input, filename, mime, default));
        Assert.False(Directory.Exists(root));
    }

    [Fact]
    public async Task Undecodable_oversized_and_excessive_dimension_uploads_are_rejected_without_files()
    {
        foreach (var bytes in new[] { Encoding.UTF8.GetBytes("<html>not a photo</html>"), new byte[PublicImageStorageOptions.MaximumBytes+1], Photo(width:10001,height:1) })
        {
            using var input = new MemoryStream(bytes);
            await Assert.ThrowsAsync<ListingOperationException>(() => Storage.SaveImageAsync(input, "photo.png", "image/png", default));
        }
        Assert.False(Directory.Exists(root));
    }

    [Fact]
    public async Task Configured_smaller_limit_is_enforced_and_delete_removes_both_variants()
    {
        var bytes = Photo();
        var restricted = new LocalFileStorageService(new(root) { MaximumUploadBytes = 10 }, NullLogger<LocalFileStorageService>.Instance);
        using var tooLarge = new MemoryStream(bytes);
        await Assert.ThrowsAsync<ListingOperationException>(() => restricted.SaveImageAsync(tooLarge, "photo.png", "image/png", default));
        using var input = new MemoryStream(bytes);
        var key = await Storage.SaveImageAsync(input, "photo.png", "image/png", default);
        await Storage.DeleteImageAsync(key, default);
        Assert.Null(await Storage.OpenPublicImageAsync(key, default)); Assert.Null(await Storage.OpenThumbnailAsync(key, default));
        await Assert.ThrowsAsync<ArgumentException>(() => Storage.DeleteImageAsync("../elsewhere.jpg", default));
    }

    public void Dispose()
    {
        var target = Path.GetFullPath(root);
        if (target.StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase)
            && Path.GetFileName(target).StartsWith("KhayaMap_Upload_Test_", StringComparison.Ordinal) && Directory.Exists(target))
            Directory.Delete(target, recursive: true);
    }
}
