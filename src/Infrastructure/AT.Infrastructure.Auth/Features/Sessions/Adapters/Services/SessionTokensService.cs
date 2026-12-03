using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using AppTemplate.Application.Auth.Features.Accounts.Ports.Accounts;
using AppTemplate.Application.Auth.Features.SecurityEvents.Ports.SecurityEventLog;
using AppTemplate.Application.Auth.Features.Sessions.Ports.SessionTokens;
using AppTemplate.Application.Core.Common.Localization;
using AppTemplate.Infrastructure.Auth.Common.Contexts;
using AppTemplate.Infrastructure.Auth.Common.Identity;
using AppTemplate.Infrastructure.Auth.Features.Sessions.Access.Tables;
using AppTemplate.Infrastructure.Auth.Features.Sessions.Configuration.Options;
using AppTemplate.Infrastructure.Core.Common.Saving;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AppTemplate.Infrastructure.Auth.Features.Sessions.Adapters.Services;

internal sealed class SessionTokensService(
    IRefreshTokenTable table,
    IRefreshTokenFamilyTable families,
    IFirstAccessTokenIssuer accessTokens,
    IAppUserDirectory directory,
    IContextUnitOfWork<AuthDbContext> unitOfWork,
    AuthDbContext context,
    TimeProvider timeProvider,
    ICurrentLanguage currentLanguage,
    IOptions<RefreshTokenOptions> options,
    ISecurityEventLog securityEventLog,
    ILogger<SessionTokensService> logger) : ISessionTokensService
{
    private const int _tokenSizeInBytes = 32;

    internal static string ComputeHash(string token) =>
        Base64Url.EncodeToString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    public async Task<LoginOutcome.Authenticated> StartSessionAsync(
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
        var (value, expiresAt) = CreateSecret(signedInAt);

        families.Start(sessionId, userId, signedInAt, client.UserAgent);
        table.Add(userId, sessionId, ComputeHash(value), signedInAt, expiresAt);
        await RememberTheSigningInLanguageAsync(userId, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new IssuedRefreshToken(value, expiresAt, sessionId);
    }

    private async Task RememberTheSigningInLanguageAsync(Guid userId, CancellationToken cancellationToken)
    {
        if (await directory.FindByIdAsync(userId, cancellationToken) is { } user)
        {
            user.Language = currentLanguage.Tag;
        }
    }

    public async Task<RefreshTokenRotation> RotateRefreshTokenAsync(
        string presentedToken,
        SessionClient client,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(presentedToken))
        {
            return RefreshTokenRotation.Rejected;
        }

        string presentedHash = ComputeHash(presentedToken);
        var grant = await table.FindAsync(presentedHash, cancellationToken);

        if (grant is null)
        {
            return RefreshTokenRotation.Rejected;
        }

        if (grant.FamilyRevokedAt is not null)
        {
            return RefreshTokenRotation.Rejected;
        }

        if (grant.RevokedAt is not null)
        {
            return await RespondToReplayAsync(grant.UserId, cancellationToken);
        }

        if (!grant.IsActiveAt(timeProvider.GetUtcNow()))
        {
            return RefreshTokenRotation.Rejected;
        }

        var (replacementValue, replacementExpiresAt) = CreateSecret(timeProvider.GetUtcNow());
        string replacementHash = ComputeHash(replacementValue);

        bool rotated = await context.Database.CreateExecutionStrategy().ExecuteInTransactionAsync(
            async ct => await RotateAsync(presentedHash, replacementHash, replacementExpiresAt, grant.FamilyId, client, ct),
            async ct => await table.FindAsync(replacementHash, ct) is not null,
            cancellationToken);

        if (!rotated)
        {
            return await RespondToReplayAsync(grant.UserId, cancellationToken);
        }

        return RefreshTokenRotation.Rotated(
            grant.UserId,
            new IssuedRefreshToken(replacementValue, replacementExpiresAt, grant.FamilyId));
    }

    public async Task<Guid?> RevokeRefreshTokenAsync(string presentedToken, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(presentedToken))
        {
            return null;
        }

        var grant = await table.FindAsync(ComputeHash(presentedToken), cancellationToken);

        if (grant is null)
        {
            return null;
        }

        await families.EndAsync(grant.UserId, grant.FamilyId, timeProvider.GetUtcNow(), cancellationToken);

        return grant.UserId;
    }

    public async Task RevokeAllRefreshTokensAsync(
        Guid userId,
        Guid? exceptSessionId = null,
        CancellationToken cancellationToken = default)
    {
        await families.RevokeAllForUserAsync(userId, exceptSessionId, timeProvider.GetUtcNow(), cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    public async Task<int> PurgeExpiredRefreshTokensAsync(DateTimeOffset asOf, CancellationToken cancellationToken = default)
    {
        int purged = await table.PurgeExpiredAsync(asOf.AddDays(-options.Value.RetentionInDays), cancellationToken);
        await families.PurgeChildlessAsync(cancellationToken);

        return purged;
    }

    private async Task<bool> RotateAsync(
        string presentedHash,
        string replacementHash,
        DateTimeOffset replacementExpiresAt,
        Guid familyId,
        SessionClient client,
        CancellationToken cancellationToken)
    {
        if (!await table.TryRotateAsync(
            presentedHash,
            replacementHash,
            timeProvider.GetUtcNow(),
            replacementExpiresAt,
            cancellationToken))
        {
            return false;
        }

        await families.MarkUsedAsync(familyId, client.UserAgent, timeProvider.GetUtcNow(), cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return true;
    }

    private async Task<RefreshTokenRotation> RespondToReplayAsync(Guid userId, CancellationToken cancellationToken)
    {
        logger.LogWarning(
            "A consumed refresh token was presented for user {UserId}. Revoking every session of the user.",
            userId);

        await securityEventLog.RecordAsync(SecurityEvent.RefreshTokenReplayDetected(userId));

        await RevokeAllRefreshTokensAsync(userId, cancellationToken: cancellationToken);

        return RefreshTokenRotation.Rejected;
    }

    private (string Value, DateTimeOffset ExpiresAt) CreateSecret(DateTimeOffset now) =>
        (Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(_tokenSizeInBytes)),
            now.AddDays(options.Value.LifetimeInDays));
}
