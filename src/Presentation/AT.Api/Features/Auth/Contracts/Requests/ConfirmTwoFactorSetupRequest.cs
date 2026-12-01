using System.Text;
using AppTemplate.Application.Core.Common.Redaction;

namespace AppTemplate.Api.Features.Auth.Contracts.Requests;

/// <summary>Carries no identity: the pending secret is the authenticated caller's own.</summary>
public sealed record ConfirmTwoFactorSetupRequest(string CurrentPassword, string Code)
{
    private bool PrintMembers(StringBuilder builder) =>
        RedactedMembers.Print(
            builder,
            (nameof(CurrentPassword), RedactedMembers.Mark),
            (nameof(Code), RedactedMembers.Mark));
}
