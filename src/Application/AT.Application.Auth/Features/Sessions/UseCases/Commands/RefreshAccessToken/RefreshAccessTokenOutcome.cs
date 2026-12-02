using System.Text;
using AppTemplate.Application.Core.Common.Redaction;

namespace AppTemplate.Application.Auth.Features.Sessions.UseCases.Commands.RefreshAccessToken;

public sealed record RefreshAccessTokenOutcome(
    string AccessToken,
    DateTimeOffset AccessTokenExpiresAt,
    string RefreshToken,
    DateTimeOffset RefreshTokenExpiresAt)
{
    private bool PrintMembers(StringBuilder builder) =>
        RedactedMembers.Print(
            builder,
            (nameof(AccessToken), RedactedMembers.Mark),
            (nameof(AccessTokenExpiresAt), AccessTokenExpiresAt),
            (nameof(RefreshToken), RedactedMembers.Mark),
            (nameof(RefreshTokenExpiresAt), RefreshTokenExpiresAt));
}
