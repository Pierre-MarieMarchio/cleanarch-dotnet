using AppTemplate.Application.Core.Common.Redaction;

namespace AppTemplate.Application.Auth.Features.Accounts.Ports.PendingRegistrations;

public sealed record RegistrationStartOutcome(
    RegistrationStartStatus Status,
    string RegistrationId,
    string? VerificationCode = null,
    string? EmailRejection = null,
    string? PasswordRejection = null,
    Guid? HolderId = null)
{
    public static RegistrationStartOutcome CodeIssued(string registrationId, string verificationCode) =>
        new(RegistrationStartStatus.CodeIssued, registrationId, verificationCode);

    public static RegistrationStartOutcome AddressTaken(string registrationId) =>
        new(RegistrationStartStatus.AddressTaken, registrationId);

    public static RegistrationStartOutcome Withheld(string registrationId, Guid? holderId) =>
        new(RegistrationStartStatus.Withheld, registrationId, HolderId: holderId);

    public static RegistrationStartOutcome Rejected(string? emailRejection, string? passwordRejection) =>
        new(RegistrationStartStatus.Rejected, string.Empty, EmailRejection: emailRejection, PasswordRejection: passwordRejection);

    public override string ToString() =>
        RedactedMembers.Describe(
            nameof(RegistrationStartOutcome),
            (nameof(Status), Status),
            (nameof(RegistrationId), RedactedMembers.Mark),
            (nameof(VerificationCode), RedactedMembers.Mark),
            (nameof(EmailRejection), EmailRejection),
            (nameof(PasswordRejection), PasswordRejection),
            (nameof(HolderId), HolderId));
}
