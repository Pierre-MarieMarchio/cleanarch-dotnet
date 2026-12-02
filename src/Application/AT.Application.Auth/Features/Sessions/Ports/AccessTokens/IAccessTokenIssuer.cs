namespace AppTemplate.Application.Auth.Features.Sessions.Ports.AccessTokens;

public interface IAccessTokenIssuer
{
    Task<IssuedAccessToken> IssueAsync(Guid userId, Guid sessionId, CancellationToken cancellationToken = default);
}
