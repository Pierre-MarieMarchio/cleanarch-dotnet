using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using AppTemplate.Application.Auth.Features.Accounts.Ports.Accounts;
using AppTemplate.Application.Auth.Features.Sessions.Ports.SessionTokens;
using AppTemplate.Infrastructure.Auth.Common.Contexts;
using AppTemplate.Infrastructure.Auth.Features.Sessions.Access.Tables;
using AppTemplate.Infrastructure.Auth.Features.Sessions.Configuration.Options;
using AppTemplate.Infrastructure.Core.Common.Saving;
using Microsoft.Extensions.Options;

namespace AppTemplate.Infrastructure.Auth.Features.Sessions.Adapters.Services;

internal sealed class RefreshTokenIssuer(
    IRefreshTokenTable table,
    IRefreshTokenFamilyTable families,
    IFirstAccessTokenIssuer accessTokens,
    SignInLanguageService language,
    IContextUnitOfWork<AuthDbContext> unitOfWork,
    TimeProvider timeProvider,
    IOptions<RefreshTokenOptions> options)
{
    private const int _tokenSizeInBytes = 32;

    internal static string ComputeHash(string token) =>
        Base64Url.EncodeToString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    internal static (string Value, DateTimeOffset ExpiresAt) CreateSecret(DateTimeOffset now, RefreshTokenOptions options) =>
        (Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(_tokenSizeInBytes)),
            now.AddDays(options.LifetimeInDays));

    internal async Task<LoginOutcome.Authenticated> StartSessionAsync(
        AccountIdentity account,
        SessionClient client,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(account);
        ArgumentNullException.ThrowIfNull(client);

        var signedInAt = timeProvider.GetUtcNow();
        Guid sessionId = Guid.CreateVersion7();

        var accessToken = await accessTokens.IssueFirstAsync(account.UserId, sessionId, signedInAt, cancellationToken);
        var refreshToken = await IssueRefreshTokenAsync(account.UserId, sessionId, signedInAt, client, cancellationToken);

        return new LoginOutcome.Authenticated(
            account.UserId,
            account.Email,
            accessToken.Value,
            accessToken.ExpiresAt,
            refreshToken.Value,
            refreshToken.ExpiresAt);
    }

    internal async Task<IssuedRefreshToken> IssueRefreshTokenAsync(
        Guid userId,
        Guid sessionId,
        DateTimeOffset signedInAt,
        SessionClient client,
        CancellationToken cancellationToken = default)
    {
        var (value, expiresAt) = CreateSecret(signedInAt, options.Value);

        families.Start(sessionId, userId, signedInAt, client.UserAgent);
        table.Add(userId, sessionId, ComputeHash(value), signedInAt, expiresAt);
        await language.RememberAsync(userId, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new IssuedRefreshToken(value, expiresAt, sessionId);
    }
}
