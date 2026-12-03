using AppTemplate.Application.Auth.Features.Sessions.Ports.AccessTokens;

namespace AppTemplate.Infrastructure.Auth.Features.Sessions.Adapters.Services;

internal sealed class NoSessionAccessTokenIssuer : IAccessTokenIssuer, IFirstAccessTokenIssuer
{
    public Task<IssuedAccessToken> IssueAsync(Guid userId, Guid sessionId, CancellationToken cancellationToken = default) =>
        throw Refusal();

    public Task<IssuedAccessToken> IssueFirstAsync(
        Guid userId,
        Guid sessionId,
        DateTimeOffset signedInAt,
        CancellationToken cancellationToken = default) =>
        throw Refusal();

    private static NotSupportedException Refusal() =>
        new(
            "This host issues no session: it composes no signing key. A use case that signs a caller in " +
            $"runs only in a host that calls {nameof(AuthModule.AddSessionTokens)}.");
}
