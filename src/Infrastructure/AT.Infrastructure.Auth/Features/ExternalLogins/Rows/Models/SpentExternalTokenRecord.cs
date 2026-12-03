namespace AppTemplate.Infrastructure.Auth.Features.ExternalLogins.Rows.Models;

internal sealed class SpentExternalTokenRecord
{
    public required string TokenHash { get; set; }

    public required DateTimeOffset ExpiresAt { get; set; }
}
