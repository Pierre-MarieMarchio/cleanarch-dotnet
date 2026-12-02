using System.Text;
using AppTemplate.Application.Core.Common.Redaction;

namespace AppTemplate.Api.Features.Auth.Contracts.Requests;

/// <summary>The address and password an account is requested with.</summary>
public sealed record RegisterRequest(string Email, string Password)
{
    private bool PrintMembers(StringBuilder builder) =>
        RedactedMembers.Print(
            builder,
            (nameof(Email), Email),
            (nameof(Password), RedactedMembers.Mark));
}
