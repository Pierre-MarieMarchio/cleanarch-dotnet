using System.Text;
using AppTemplate.Application.Core.Common.Redaction;

namespace AppTemplate.Api.Features.Auth.Contracts.Requests;

/// <summary>
/// The new address and the token mailed to it, sent in the body as <see
/// cref="ConfirmEmailRequest"/> is.
/// </summary>
public sealed record ConfirmEmailChangeRequest(string NewEmail, string Token)
{
    private bool PrintMembers(StringBuilder builder) =>
        RedactedMembers.Print(
            builder,
            (nameof(NewEmail), NewEmail),
            (nameof(Token), RedactedMembers.Mark));
}
