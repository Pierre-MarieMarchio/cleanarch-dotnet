using Microsoft.AspNetCore.Identity;

namespace AppTemplate.Infrastructure.Auth.Common.Identity;

public sealed class AppUser : IdentityUser<Guid>
{
    public DateTimeOffset CreatedAt { get; set; }

    public string? Language { get; set; }
}
