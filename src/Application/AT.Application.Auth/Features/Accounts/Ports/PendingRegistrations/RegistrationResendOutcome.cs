using AppTemplate.Application.Core.Common.Redaction;

namespace AppTemplate.Application.Auth.Features.Accounts.Ports.PendingRegistrations;

public sealed record RegistrationResendOutcome(
    RegistrationResendStatus Status,
    string? Email = null,
    string? Language = null,
    string? VerificationCode = null,
    Guid? HolderId = null)
{
    public static RegistrationResendOutcome Refused { get; } = new(RegistrationResendStatus.Refused);

    public static RegistrationResendOutcome Withheld(Guid? holderId) =>
        new(RegistrationResendStatus.Withheld, HolderId: holderId);

    public static RegistrationResendOutcome CodeIssued(string email, string language, string verificationCode) =>
        new(RegistrationResendStatus.CodeIssued, email, language, verificationCode);

    public static RegistrationResendOutcome AddressTaken(string email, string language) =>
        new(RegistrationResendStatus.AddressTaken, email, language);

    public override string ToString() =>
        RedactedMembers.Describe(
            nameof(RegistrationResendOutcome),
            (nameof(Status), Status),
            (nameof(Email), Email),
            (nameof(Language), Language),
            (nameof(VerificationCode), RedactedMembers.Mark),
            (nameof(HolderId), HolderId));
}
