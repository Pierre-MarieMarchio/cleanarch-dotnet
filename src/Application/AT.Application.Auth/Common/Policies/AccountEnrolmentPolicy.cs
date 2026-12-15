using AppTemplate.Application.Auth.Features.Accounts.Ports.Accounts;
using AppTemplate.Application.Auth.Features.SecurityEvents.Ports.SecurityEventLog;

namespace AppTemplate.Application.Auth.Common.Policies;

public sealed class AccountEnrolmentPolicy(
    AccountDeletionPolicy deletion,
    ISecurityEventLog securityEventLog)
{
    public async Task RecordAsync(
        AccountIdentity account,
        Guid? replacedUserId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(account);

        if (replacedUserId is { } replaced)
        {
            await deletion.AnnounceAsync(replaced, cancellationToken);
        }

        await securityEventLog.RecordAsync(SecurityEvent.Registered(account.UserId));
    }
}
