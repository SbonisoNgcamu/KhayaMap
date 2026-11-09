namespace KhayaMap.Application.Interfaces.Services;

public sealed record StoredPublicImage(Stream Content, string ContentType);

public interface IFileStorageService
{
    Task<StoredPublicImage?> OpenPublicImageAsync(string storageKey, CancellationToken cancellationToken);
    Task<StoredPublicImage?> OpenThumbnailAsync(string storageKey, CancellationToken cancellationToken);
    Task<string> SaveImageAsync(Stream content, string fileName, string contentType, CancellationToken cancellationToken);
    Task DeleteImageAsync(string storageKey, CancellationToken cancellationToken);
}
