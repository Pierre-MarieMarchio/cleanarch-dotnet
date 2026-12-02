using System.Text;
using AppTemplate.Application.Core.Common.Redaction;

namespace AppTemplate.Api.Features.Auth.Contracts.Requests;

/// <summary>
/// The proof the account demands: its current password, a two-factor code, or neither when
/// provider-linked.
/// </summary>
public sealed record DeleteMyAccountRequest(string? CurrentPassword, string? TwoFactorCode)
{
    private bool PrintMembers(StringBuilder builder) =>
        RedactedMembers.Print(
            builder,
            (nameof(CurrentPassword), RedactedMembers.Mark),
            (nameof(TwoFactorCode), RedactedMembers.Mark));
}
