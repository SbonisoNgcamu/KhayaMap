using System.Data.Common;
using KhayaMap.Application.Interfaces.Repositories;
using KhayaMap.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace KhayaMap.Infrastructure.Repositories;

public sealed class DatabaseReadinessRepository(KhayaMapDbContext db, ILogger<DatabaseReadinessRepository> logger)
    : IDatabaseReadinessRepository
{
    public async Task<bool> IsReadyAsync(CancellationToken cancellationToken)
    {
        try
        {
            var pending = await db.Database.GetPendingMigrationsAsync(cancellationToken);
            return !pending.Any() && await db.Provinces.AsNoTracking().CountAsync(cancellationToken) == 9;
        }
        catch (Exception exception) when (exception is DbException or InvalidOperationException)
        {
            // Do not emit connection strings or raw database errors from a public readiness probe.
            logger.LogWarning("Database readiness check failed ({ErrorType}).", exception.GetType().Name);
            return false;
        }
    }
}
