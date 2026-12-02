using System.Text;
using AppTemplate.Application.Core.Common.Redaction;

namespace AppTemplate.Api.Features.Auth.Contracts.Requests;

public sealed record LoginRequest(string Email, string Password)
{
    private bool PrintMembers(StringBuilder builder) =>
        RedactedMembers.Print(
            builder,
            (nameof(Email), Email),
            (nameof(Password), RedactedMembers.Mark));
}
