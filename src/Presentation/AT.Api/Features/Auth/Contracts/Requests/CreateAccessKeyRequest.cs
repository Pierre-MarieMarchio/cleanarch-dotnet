using System.Text;
using AppTemplate.Application.Core.Common.Redaction;

namespace AppTemplate.Api.Features.Auth.Contracts.Requests;

/// <summary>A name, the scopes, an optional expiry and the proof of a recent sign-in for a new access key.</summary>
/// <param name="Name">A label for the key, shown in the access key list.</param>
/// <param name="Scopes">What the key may do: <c>read</c>, <c>write</c>, or both.</param>
/// <param name="ExpiresAt">When the key stops working: in the future, and within <c>AccessKeys:MaximumLifetimeInDays</c> of now; <c>null</c> for the latest the setting allows.</param>
/// <param name="CurrentPassword">The account's password, when it has one.</param>
/// <param name="TwoFactorCode">A two-factor or recovery code, when the account has armed the second factor.</param>
public sealed record CreateAccessKeyRequest(
    string Name,
    IReadOnlyList<string> Scopes,
    DateTimeOffset? ExpiresAt,
    string? CurrentPassword,
    string? TwoFactorCode)
{
    private bool PrintMembers(StringBuilder builder) =>
        RedactedMembers.Print(
            builder,
            (nameof(Name), Name),
            (nameof(Scopes), Scopes),
            (nameof(ExpiresAt), ExpiresAt),
            (nameof(CurrentPassword), RedactedMembers.Mark),
            (nameof(TwoFactorCode), RedactedMembers.Mark));
}
