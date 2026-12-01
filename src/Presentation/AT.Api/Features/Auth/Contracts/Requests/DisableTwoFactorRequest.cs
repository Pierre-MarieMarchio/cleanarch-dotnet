using System.Text;
using AppTemplate.Application.Core.Common.Redaction;

namespace AppTemplate.Api.Features.Auth.Contracts.Requests;

/// <summary>
/// The proof of a recent sign-in; carries no identity: the account is the authenticated caller's own.
/// </summary>
/// <param name="CurrentPassword">The account's password.</param>
/// <param name="TwoFactorCode">A two-factor or recovery code.</param>
public sealed record DisableTwoFactorRequest(string? CurrentPassword, string? TwoFactorCode)
{
    private bool PrintMembers(StringBuilder builder) =>
        RedactedMembers.Print(
            builder,
            (nameof(CurrentPassword), RedactedMembers.Mark),
            (nameof(TwoFactorCode), RedactedMembers.Mark));
}
