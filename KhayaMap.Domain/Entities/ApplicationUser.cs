using Microsoft.AspNetCore.Identity;

namespace KhayaMap.Domain.Entities;

public sealed class ApplicationUser : IdentityUser
{
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
