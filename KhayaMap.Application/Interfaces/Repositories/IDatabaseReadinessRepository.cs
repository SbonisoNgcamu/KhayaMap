namespace KhayaMap.Application.Interfaces.Repositories;

public interface IDatabaseReadinessRepository
{
    Task<bool> IsReadyAsync(CancellationToken cancellationToken);
}
