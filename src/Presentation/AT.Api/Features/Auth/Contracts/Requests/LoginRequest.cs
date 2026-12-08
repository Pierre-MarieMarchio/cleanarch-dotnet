using AppTemplate.Application.Core.Common.Redaction;

namespace AppTemplate.Api.Features.Auth.Contracts.Requests;

public sealed record LoginRequest(string Email, string Password)
{
    public override string ToString() =>
        RedactedMembers.Describe(
            nameof(LoginRequest),
            (nameof(Email), Email),
            (nameof(Password), RedactedMembers.Mark));
}
