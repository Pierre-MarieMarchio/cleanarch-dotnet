using AppTemplate.Api.Features.Maintenance.Jobs;

namespace AppTemplate.Api.Features.Auth.Jobs;

internal sealed class AuthPurgeOptions
{
    public const string SectionName = JobsMaintenanceOptions.SectionName;

    public bool PurgeExpiredRefreshTokensEnabled { get; set; } = true;

    public bool PurgeExpiredSecurityEventsEnabled { get; set; } = true;

    public bool PurgeExpiredPendingRegistrationsEnabled { get; set; } = true;

    public bool PurgeUnconfirmedAccountsEnabled { get; set; } = true;
}
