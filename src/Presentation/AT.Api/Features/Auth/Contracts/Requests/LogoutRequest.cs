using AppTemplate.Application.Core.Common.Redaction;

namespace AppTemplate.Api.Features.Auth.Contracts.Requests;

public sealed record LogoutRequest(string RefreshToken)
{
    public override string ToString() =>
        RedactedMembers.Describe(
            nameof(LogoutRequest),
            (nameof(RefreshToken), RedactedMembers.Mark));
}
