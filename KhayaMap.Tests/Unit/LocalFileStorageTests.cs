using KhayaMap.Infrastructure.Storage;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace KhayaMap.Tests.Unit;

public sealed class LocalFileStorageTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "KhayaMap_Image_Test_" + Guid.NewGuid().ToString("N"));
    private readonly List<string> files = [];
    private static readonly byte[] Png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jY0kAAAAASUVORK5CYII=");
    private LocalFileStorageService Storage => new(new(root), NullLogger<LocalFileStorageService>.Instance);

    public LocalFileStorageTests() => Directory.CreateDirectory(root);

    [Fact]
    public async Task Valid_png_can_be_read_with_the_correct_media_type()
    {
        var key = await WriteAsync(Png, ".png");
        var image = await Storage.OpenPublicImageAsync(key, CancellationToken.None);
        Assert.NotNull(image);
        await using var stream = image.Content;
        Assert.Equal("image/png", image.ContentType);
        Assert.Equal(Png.Length, stream.Length);
        Assert.Equal(0, stream.Position);
    }

    [Theory]
    [InlineData("../private.png")]
    [InlineData("/private.png")]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa.png:payload")]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa.svg")]
    [InlineData("https://example.invalid/image.png")]
    public async Task Unsafe_storage_keys_are_rejected(string key) =>
        Assert.Null(await Storage.OpenPublicImageAsync(key, CancellationToken.None));

    [Fact]
    public async Task Extension_signature_mismatch_is_rejected()
    {
        var key = await WriteAsync(Png, ".jpg");
        Assert.Null(await Storage.OpenPublicImageAsync(key, CancellationToken.None));
    }

    [Fact]
    public async Task Executable_or_html_content_is_not_served_as_an_image()
    {
        var key = await WriteAsync("<html><script>alert(1)</script></html>"u8.ToArray(), ".png");
        Assert.Null(await Storage.OpenPublicImageAsync(key, CancellationToken.None));
    }

    [Fact]
    public async Task Missing_images_return_null() =>
        Assert.Null(await Storage.OpenPublicImageAsync($"{Guid.NewGuid():N}.png", CancellationToken.None));

    [Fact]
    public async Task Oversize_files_are_rejected_before_serving()
    {
        var key = await WriteAsync(Png, ".png");
        using (var file = new FileStream(Path.Combine(root, key), FileMode.Open, FileAccess.Write))
            file.SetLength(PublicImageStorageOptions.MaximumBytes + 1);
        Assert.Null(await Storage.OpenPublicImageAsync(key, CancellationToken.None));
    }

    private async Task<string> WriteAsync(byte[] content, string extension)
    {
        var key = Guid.NewGuid().ToString("N") + extension;
        var path = Path.Combine(root, key);
        files.Add(path);
        await File.WriteAllBytesAsync(path, content);
        return key;
    }

    public void Dispose()
    {
        foreach (var path in files) File.Delete(path);
        Directory.Delete(root); // Non-recursive, exact directory created by this test instance.
    }
}
