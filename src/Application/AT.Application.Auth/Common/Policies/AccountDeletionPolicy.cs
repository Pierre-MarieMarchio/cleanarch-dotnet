using AppTemplate.Application.Auth.Features.SecurityEvents.Ports.SecurityEventLog;
using AppTemplate.Application.Core.Common.Events;
using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Domain.Core.Common.Primitives;

namespace AppTemplate.Application.Auth.Common.Policies;

public sealed class AccountDeletionPolicy(
    ISecurityEventLog securityEventLog,
    IDomainEventPublisher domainEvents,
    TimeProvider timeProvider)
{
    public async Task AnnounceAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        await securityEventLog.RecordAsync(SecurityEvent.AccountDeleted(userId));

        await domainEvents.PublishAsync(
            new UserAccountDeleted(UserId.Create(userId), timeProvider.GetUtcNow()),
            cancellationToken);
    }
}
