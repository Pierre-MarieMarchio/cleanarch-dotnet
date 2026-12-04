using AppTemplate.Application.Core.Common.Redaction;

namespace AppTemplate.Api.Features.Auth.Contracts.Responses;

/// <param name="RecoveryCodes">Shown once and never retrievable again.</param>
public sealed record ConfirmTwoFactorSetupResponse(IReadOnlyList<string> RecoveryCodes)
{
    public override string ToString() =>
        RedactedMembers.Describe(
            nameof(ConfirmTwoFactorSetupResponse),
            (nameof(RecoveryCodes), RedactedMembers.Mark));
}
