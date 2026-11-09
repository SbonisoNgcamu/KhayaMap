namespace KhayaMap.Application.Interfaces.Services;

public interface IDatabaseInitializer
{
    Task InitializeAsync(CancellationToken cancellationToken);
}
