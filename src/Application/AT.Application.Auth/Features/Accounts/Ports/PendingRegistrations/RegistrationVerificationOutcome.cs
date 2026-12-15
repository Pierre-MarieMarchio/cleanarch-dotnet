using AppTemplate.Application.Core.Common.Redaction;

namespace AppTemplate.Application.Auth.Features.Accounts.Ports.PendingRegistrations;

public sealed record RegistrationVerificationOutcome(
    bool Verified,
    string? Email = null,
    string? PasswordHash = null,
    string? Language = null)
{
    public static RegistrationVerificationOutcome Invalid { get; } = new(Verified: false);

    public static RegistrationVerificationOutcome Accepted(string email, string passwordHash, string language) =>
        new(Verified: true, email, passwordHash, language);

    public override string ToString() =>
        RedactedMembers.Describe(
            nameof(RegistrationVerificationOutcome),
            (nameof(Verified), Verified),
            (nameof(Email), Email),
            (nameof(PasswordHash), RedactedMembers.Mark),
            (nameof(Language), Language));
}
