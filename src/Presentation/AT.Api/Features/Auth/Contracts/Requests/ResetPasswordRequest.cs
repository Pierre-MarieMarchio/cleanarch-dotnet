using AppTemplate.Application.Core.Common.Redaction;

namespace AppTemplate.Api.Features.Auth.Contracts.Requests;

/// <summary>
/// The reset token mailed to the address and the new password, sent in the body as <see
/// cref="ConfirmEmailChangeRequest"/> is.
/// </summary>
public sealed record ResetPasswordRequest(string Email, string Token, string NewPassword)
{
    public override string ToString() =>
        RedactedMembers.Describe(
            nameof(ResetPasswordRequest),
            (nameof(Email), Email),
            (nameof(Token), RedactedMembers.Mark),
            (nameof(NewPassword), RedactedMembers.Mark));
}
