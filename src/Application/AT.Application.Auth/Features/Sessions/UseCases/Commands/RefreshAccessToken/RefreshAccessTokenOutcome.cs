using AppTemplate.Application.Core.Common.Redaction;

namespace AppTemplate.Application.Auth.Features.Sessions.UseCases.Commands.RefreshAccessToken;

public sealed record RefreshAccessTokenOutcome(
    string AccessToken,
    DateTimeOffset AccessTokenExpiresAt,
    string RefreshToken,
    DateTimeOffset RefreshTokenExpiresAt)
{
    public override string ToString() =>
        RedactedMembers.Describe(
            nameof(RefreshAccessTokenOutcome),
            (nameof(AccessToken), RedactedMembers.Mark),
            (nameof(AccessTokenExpiresAt), AccessTokenExpiresAt),
            (nameof(RefreshToken), RedactedMembers.Mark),
            (nameof(RefreshTokenExpiresAt), RefreshTokenExpiresAt));
}
