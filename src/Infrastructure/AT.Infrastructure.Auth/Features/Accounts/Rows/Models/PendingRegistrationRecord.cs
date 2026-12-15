namespace AppTemplate.Infrastructure.Auth.Features.Accounts.Rows.Models;

internal sealed class PendingRegistrationRecord
{
    public required Guid Id { get; set; }

    public required string SecretHash { get; set; }

    public required string CodeHash { get; set; }

    public required string Email { get; set; }

    public required string NormalizedEmail { get; set; }

    public string? PasswordHash { get; set; }

    public required string Language { get; set; }

    public required bool IsDecoy { get; set; }

    public required DateTimeOffset CreatedAt { get; set; }

    public required DateTimeOffset CodeIssuedAt { get; set; }

    public required DateTimeOffset CodeExpiresAt { get; set; }

    public required DateTimeOffset ExpiresAt { get; set; }

    public int FailedAttempts { get; set; }

    public int Resends { get; set; }
}
