using AppTemplate.Application.Core.Common.Redaction;

namespace AppTemplate.Application.Auth.Features.TwoFactor.UseCases.Commands.SetUpTwoFactor;

public sealed record SetUpTwoFactorOutcome(string SharedKey, string AuthenticatorUri)
{
    public override string ToString() =>
        RedactedMembers.Describe(
            nameof(SetUpTwoFactorOutcome),
            (nameof(SharedKey), RedactedMembers.Mark),
            (nameof(AuthenticatorUri), AuthenticatorUri));
}
