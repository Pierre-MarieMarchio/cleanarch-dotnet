namespace AppTemplate.Infrastructure.Auth.Features.Accounts.Access.Tables;

internal sealed record RegistrationCodeGrant(string CodeHash, DateTimeOffset IssuedAt, DateTimeOffset ExpiresAt);
