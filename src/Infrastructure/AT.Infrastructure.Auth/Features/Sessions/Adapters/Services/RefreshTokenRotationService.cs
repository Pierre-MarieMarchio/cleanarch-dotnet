using AppTemplate.Application.Auth.Features.Sessions.Ports.SessionTokens;
using AppTemplate.Infrastructure.Auth.Common.Contexts;
using AppTemplate.Infrastructure.Auth.Features.Sessions.Access.Tables;
using AppTemplate.Infrastructure.Auth.Features.Sessions.Configuration.Options;
using AppTemplate.Infrastructure.Core.Common.Saving;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace AppTemplate.Infrastructure.Auth.Features.Sessions.Adapters.Services;

internal sealed class RefreshTokenRotationService(
    IRefreshTokenTable table,
    IRefreshTokenFamilyTable families,
    IContextUnitOfWork<AuthDbContext> unitOfWork,
    AuthDbContext context,
    TimeProvider timeProvider,
    IOptions<RefreshTokenOptions> options)
{
    internal async Task<RefreshTokenRotation> RotateAsync(
        string presentedToken,
        SessionClient client,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(presentedToken))
        {
            return RefreshTokenRotation.Rejected;
        }

        string presentedHash = RefreshTokenIssuer.ComputeHash(presentedToken);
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
            return RefreshTokenRotation.Replayed(grant.UserId);
        }

        var now = timeProvider.GetUtcNow();

        if (!grant.IsActiveAt(now))
        {
            return RefreshTokenRotation.Rejected;
        }

        var sessionEndsAt = await FindSessionEndAsync(grant, cancellationToken);

        if (sessionEndsAt <= now)
        {
            return RefreshTokenRotation.Rejected;
        }

        var (replacementValue, secretExpiresAt) = RefreshTokenIssuer.CreateSecret(now, options.Value);
        var replacementExpiresAt = sessionEndsAt < secretExpiresAt ? sessionEndsAt.Value : secretExpiresAt;
        string replacementHash = RefreshTokenIssuer.ComputeHash(replacementValue);

        bool rotated = await context.Database.CreateExecutionStrategy().ExecuteInTransactionAsync(
            async ct => await RotateAsync(presentedHash, replacementHash, replacementExpiresAt, grant.FamilyId, client, ct),
            async ct => await table.FindAsync(replacementHash, ct) is not null,
            cancellationToken);

        return rotated
            ? RefreshTokenRotation.Rotated(grant.UserId, new IssuedRefreshToken(replacementValue, replacementExpiresAt, grant.FamilyId))
            : RefreshTokenRotation.Replayed(grant.UserId);
    }

    internal async Task<Guid?> RevokeAsync(string presentedToken, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(presentedToken))
        {
            return null;
        }

        var grant = await table.FindAsync(RefreshTokenIssuer.ComputeHash(presentedToken), cancellationToken);

        if (grant is null)
        {
            return null;
        }

        await families.EndAsync(grant.UserId, grant.FamilyId, timeProvider.GetUtcNow(), cancellationToken);

        return grant.UserId;
    }

    internal async Task RevokeAllAsync(
        Guid userId,
        Guid? exceptSessionId = null,
        CancellationToken cancellationToken = default)
    {
        await families.RevokeAllForUserAsync(userId, exceptSessionId, timeProvider.GetUtcNow(), cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    internal async Task<int> PurgeExpiredAsync(DateTimeOffset asOf, CancellationToken cancellationToken = default)
    {
        int purged = await table.PurgeExpiredAsync(asOf.AddDays(-options.Value.RetentionInDays), cancellationToken);
        await families.PurgeChildlessAsync(cancellationToken);

        return purged;
    }

    private async Task<DateTimeOffset?> FindSessionEndAsync(RefreshTokenGrant grant, CancellationToken cancellationToken)
    {
        if (options.Value.MaximumSessionLifetimeInDays is not { } maximum)
        {
            return null;
        }

        var signedInAt = await families.FindCreatedAtAsync(grant.UserId, grant.FamilyId, cancellationToken);

        return signedInAt?.AddDays(maximum) ?? DateTimeOffset.MinValue;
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
}
