using AppTemplate.Application.Auth.Features.Accounts.Ports.Accounts;

namespace AppTemplate.Application.Auth.Features.Sessions.Ports.SessionTokens;

public interface ISessionTokensService
{
    Task<LoginOutcome.Authenticated> StartSessionAsync(
        AccountIdentity account,
        SessionClient client,
        CancellationToken cancellationToken = default);

    Task<RefreshTokenRotation> RotateRefreshTokenAsync(
        string presentedToken,
        SessionClient client,
        CancellationToken cancellationToken = default);

    Task<Guid?> RevokeRefreshTokenAsync(string presentedToken, CancellationToken cancellationToken = default);

    Task RevokeAllRefreshTokensAsync(
        Guid userId,
        Guid? exceptSessionId = null,
        CancellationToken cancellationToken = default);

    Task<int> PurgeExpiredRefreshTokensAsync(DateTimeOffset asOf, CancellationToken cancellationToken = default);
}
