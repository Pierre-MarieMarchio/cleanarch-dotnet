using AppTemplate.Application.Auth.Features.Accounts.Ports.Accounts;
using AppTemplate.Application.Auth.Features.Sessions.Ports.SessionTokens;
using NSubstitute;

namespace AppTemplate.Application.Auth.UnitTests.TestDoubles;

internal static class TheSessionTokens
{
    public static void StartEachSessionWith(
        this ISessionTokensService sessionTokens,
        string accessToken,
        DateTimeOffset accessTokenExpiresAt,
        string refreshToken,
        DateTimeOffset refreshTokenExpiresAt) =>
        sessionTokens.StartSessionAsync(Arg.Any<AccountIdentity>(), Arg.Any<SessionClient>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                var account = call.Arg<AccountIdentity>();

                return new LoginOutcome.Authenticated(
                    account.UserId,
                    account.Email,
                    accessToken,
                    accessTokenExpiresAt,
                    refreshToken,
                    refreshTokenExpiresAt);
            });
}
