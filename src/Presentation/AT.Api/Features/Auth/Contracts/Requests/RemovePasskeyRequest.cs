using System.Text;
using AppTemplate.Application.Core.Common.Redaction;

namespace AppTemplate.Api.Features.Auth.Contracts.Requests;

/// <summary>The proof of a recent sign-in that removing one of the caller's passkeys demands.</summary>
/// <param name="CurrentPassword">The account's password, when it has one.</param>
/// <param name="TwoFactorCode">A two-factor or recovery code, when the account has armed the second factor.</param>
public sealed record RemovePasskeyRequest(string? CurrentPassword, string? TwoFactorCode)
{
    private bool PrintMembers(StringBuilder builder) =>
        RedactedMembers.Print(
            builder,
            (nameof(CurrentPassword), RedactedMembers.Mark),
            (nameof(TwoFactorCode), RedactedMembers.Mark));
}
