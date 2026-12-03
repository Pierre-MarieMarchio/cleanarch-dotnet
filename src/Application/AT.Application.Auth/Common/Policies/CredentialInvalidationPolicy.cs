using AppTemplate.Application.Auth.Features.Accounts.Ports.SecurityStamps;
using AppTemplate.Application.Auth.Features.SecurityEvents.Ports.SecurityEventLog;
using AppTemplate.Application.Auth.Features.Sessions.Ports.SessionTokens;

namespace AppTemplate.Application.Auth.Common.Policies;

public sealed class CredentialInvalidationPolicy(
    ISecurityStampService securityStamps,
    ISessionTokensService sessionTokens,
    ISecurityEventLog securityEventLog)
{
    public Task InvalidateAsync(Guid userId, CancellationToken cancellationToken = default) =>
        InvalidateSessionsAsync(userId, sparedSessionId: null, cancellationToken);

    public Task InvalidateOtherSessionsAsync(
        Guid userId,
        Guid? currentSessionId,
        CancellationToken cancellationToken = default) =>
        InvalidateSessionsAsync(userId, currentSessionId, cancellationToken);

    private async Task InvalidateSessionsAsync(Guid userId, Guid? sparedSessionId, CancellationToken cancellationToken)
    {
        await sessionTokens.RevokeAllRefreshTokensAsync(userId, sparedSessionId, cancellationToken);

        if (await securityStamps.RotateAsync(userId, cancellationToken))
        {
            await securityEventLog.RecordAsync(SecurityEvent.SecurityStampRotated(userId));
        }
    }
}
