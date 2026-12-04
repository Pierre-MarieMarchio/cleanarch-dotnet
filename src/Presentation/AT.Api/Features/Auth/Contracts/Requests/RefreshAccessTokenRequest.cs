using AppTemplate.Application.Core.Common.Redaction;

namespace AppTemplate.Api.Features.Auth.Contracts.Requests;

public sealed record RefreshAccessTokenRequest(string RefreshToken)
{
    public override string ToString() =>
        RedactedMembers.Describe(
            nameof(RefreshAccessTokenRequest),
            (nameof(RefreshToken), RedactedMembers.Mark));
}
