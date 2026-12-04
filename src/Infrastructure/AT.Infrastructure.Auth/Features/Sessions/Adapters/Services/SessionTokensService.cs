using AppTemplate.Application.Auth.Features.Accounts.Ports.Accounts;
using AppTemplate.Application.Auth.Features.Sessions.Ports.SessionTokens;

namespace AppTemplate.Infrastructure.Auth.Features.Sessions.Adapters.Services;

internal sealed class SessionTokensService(RefreshTokenIssuer issuer, RefreshTokenRotationService rotation) : ISessionTokensService
{
    public Task<LoginOutcome.Authenticated> StartSessionAsync(
        AccountIdentity account,
        SessionClient client,
        CancellationToken cancellationToken = default) =>
        issuer.StartSessionAsync(account, client, cancellationToken);

    public Task<RefreshTokenRotation> RotateRefreshTokenAsync(
        string presentedToken,
        SessionClient client,
        CancellationToken cancellationToken = default) =>
        rotation.RotateAsync(presentedToken, client, cancellationToken);

    public Task<Guid?> RevokeRefreshTokenAsync(string presentedToken, CancellationToken cancellationToken = default) =>
        rotation.RevokeAsync(presentedToken, cancellationToken);

    public Task RevokeAllRefreshTokensAsync(
        Guid userId,
        Guid? exceptSessionId = null,
        CancellationToken cancellationToken = default) =>
        rotation.RevokeAllAsync(userId, exceptSessionId, cancellationToken);

    public Task<int> PurgeExpiredRefreshTokensAsync(DateTimeOffset asOf, CancellationToken cancellationToken = default) =>
        rotation.PurgeExpiredAsync(asOf, cancellationToken);
}
