using System.Text;
using AppTemplate.Application.Core.Common.Redaction;

namespace AppTemplate.Application.Auth.Features.TwoFactor.Ports.TwoFactor;

public sealed record TwoFactorConfirmationOutcome(
    TwoFactorConfirmationStatus Status,
    IReadOnlyList<string>? RecoveryCodes = null)
{
    public static TwoFactorConfirmationOutcome InvalidCode { get; } = new(TwoFactorConfirmationStatus.InvalidCode);

    public static TwoFactorConfirmationOutcome NoSuchAccount { get; } = new(TwoFactorConfirmationStatus.NoSuchAccount);

    public static TwoFactorConfirmationOutcome AlreadyEnabled { get; } = new(TwoFactorConfirmationStatus.AlreadyEnabled);

    public static TwoFactorConfirmationOutcome Rejected { get; } = new(TwoFactorConfirmationStatus.Rejected);

    public static TwoFactorConfirmationOutcome Confirmed(IReadOnlyList<string> recoveryCodes) =>
        new(TwoFactorConfirmationStatus.Confirmed, recoveryCodes);

    private bool PrintMembers(StringBuilder builder) =>
        RedactedMembers.Print(
            builder,
            (nameof(Status), Status),
            (nameof(RecoveryCodes), RedactedMembers.Mark));
}
