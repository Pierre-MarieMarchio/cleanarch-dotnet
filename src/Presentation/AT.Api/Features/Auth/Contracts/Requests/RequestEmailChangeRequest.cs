using System.Text;
using AppTemplate.Application.Core.Common.Redaction;

namespace AppTemplate.Api.Features.Auth.Contracts.Requests;

/// <summary>The new address and the proof of a recent sign-in of the authenticated caller's own account.</summary>
/// <param name="CurrentPassword">The account's password, when it has one.</param>
/// <param name="NewEmail">The address to move the account to.</param>
/// <param name="TwoFactorCode">A two-factor or recovery code, when the account has armed the second factor.</param>
public sealed record RequestEmailChangeRequest(string? CurrentPassword, string NewEmail, string? TwoFactorCode)
{
    private bool PrintMembers(StringBuilder builder) =>
        RedactedMembers.Print(
            builder,
            (nameof(CurrentPassword), RedactedMembers.Mark),
            (nameof(NewEmail), NewEmail),
            (nameof(TwoFactorCode), RedactedMembers.Mark));
}
