using System.Text;
using AppTemplate.Application.Core.Common.Redaction;

namespace AppTemplate.Api.Features.Auth.Contracts.Responses;

/// <param name="RecoveryCodes">Shown once and never retrievable again.</param>
public sealed record ConfirmTwoFactorSetupResponse(IReadOnlyList<string> RecoveryCodes)
{
    private bool PrintMembers(StringBuilder builder) =>
        RedactedMembers.Print(
            builder,
            (nameof(RecoveryCodes), RedactedMembers.Mark));
}
