using AppTemplate.Application.Core.Common.Redaction;

namespace AppTemplate.Api.Features.Auth.Contracts.Requests;

/// <summary>Carries no identity: the account is the authenticated caller's own.</summary>
public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword)
{
    public override string ToString() =>
        RedactedMembers.Describe(
            nameof(ChangePasswordRequest),
            (nameof(CurrentPassword), RedactedMembers.Mark),
            (nameof(NewPassword), RedactedMembers.Mark));
}
