using AppTemplate.Application.Core.Common.Redaction;

namespace AppTemplate.Api.Features.Auth.Contracts.Requests;

/// <summary>The address and password an account is requested with.</summary>
public sealed record RegisterRequest(string Email, string Password)
{
    public override string ToString() =>
        RedactedMembers.Describe(
            nameof(RegisterRequest),
            (nameof(Email), Email),
            (nameof(Password), RedactedMembers.Mark));
}
