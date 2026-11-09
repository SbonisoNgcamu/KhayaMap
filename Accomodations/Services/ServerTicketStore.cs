using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.Extensions.Caching.Memory;

namespace Accomodations.Services;

// Browser cookies contain only a Data-Protection-protected random session reference.
// Tickets and API credentials stay on this MVC server and are removed on logout/expiry.
public sealed class ServerTicketStore : ITicketStore, IDisposable
{
    private readonly MemoryCache cache = new(new MemoryCacheOptions { SizeLimit = 10000 });

    public async Task<string> StoreAsync(AuthenticationTicket ticket)
    {
        var key = Guid.NewGuid().ToString("N");
        await RenewAsync(key, ticket);
        return key;
    }

    public Task RenewAsync(string key, AuthenticationTicket ticket)
    {
        cache.Set(key, TicketSerializer.Default.Serialize(ticket), new MemoryCacheEntryOptions
        { AbsoluteExpiration = ticket.Properties.ExpiresUtc ?? DateTimeOffset.UtcNow.AddMinutes(30), Size = 1 });
        return Task.CompletedTask;
    }

    public Task<AuthenticationTicket?> RetrieveAsync(string key)
        => Task.FromResult(cache.TryGetValue<byte[]>(key, out var bytes) && bytes is not null
            ? TicketSerializer.Default.Deserialize(bytes) : null);

    public Task RemoveAsync(string key) { cache.Remove(key); return Task.CompletedTask; }
    public void Dispose() => cache.Dispose();
}
