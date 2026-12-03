using AppTemplate.Application.Auth.Features.Sessions.Ports.AccessTokens;

namespace AppTemplate.Infrastructure.Auth.Features.Sessions.Adapters.Services;

internal interface IFirstAccessTokenIssuer
{
    Task<IssuedAccessToken> IssueFirstAsync(
        Guid userId,
        Guid sessionId,
        DateTimeOffset signedInAt,
        CancellationToken cancellationToken = default);
}
