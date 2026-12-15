using AppTemplate.Api.Common.Jobs;
using AppTemplate.Api.Features.Maintenance.Jobs;
using AppTemplate.Application.Auth.Features.Accounts.UseCases.Commands.PurgeExpiredPendingRegistrations;
using AppTemplate.Application.Auth.Features.Accounts.UseCases.Commands.PurgeUnconfirmedAccounts;
using AppTemplate.Application.Auth.Features.SecurityEvents.UseCases.Commands.PurgeExpiredSecurityEvents;
using AppTemplate.Application.Auth.Features.Sessions.UseCases.Commands.PurgeExpiredRefreshTokens;
using Microsoft.Extensions.Options;

namespace AppTemplate.Api.Features.Auth.Jobs;

internal sealed class AuthJobs : IFeatureJobs
{
    public void Add(IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddOptions<AuthPurgeOptions>()
            .Bind(configuration.GetSection(AuthPurgeOptions.SectionName));

        services.AddMaintenanceTask<PurgeExpiredRefreshTokensCommand>(
            "expired refresh-token grants",
            "Rotated and expired grants will accumulate: nothing else removes them.",
            provider => provider.GetRequiredService<IOptions<AuthPurgeOptions>>()
                .Value.PurgeExpiredRefreshTokensEnabled);

        services.AddMaintenanceTask<PurgeExpiredSecurityEventsCommand>(
            "expired security events",
            "Aged-out events will accumulate: nothing else removes them, a deleted account's included.",
            provider => provider.GetRequiredService<IOptions<AuthPurgeOptions>>()
                .Value.PurgeExpiredSecurityEventsEnabled);

        services.AddMaintenanceTask<PurgeExpiredPendingRegistrationsCommand>(
            "expired pending registrations",
            "Dead registrations will accumulate: nothing else removes them.",
            provider => provider.GetRequiredService<IOptions<AuthPurgeOptions>>()
                .Value.PurgeExpiredPendingRegistrationsEnabled);

        services.AddMaintenanceTask<PurgeUnconfirmedAccountsCommand>(
            "unconfirmed accounts",
            "Accounts whose address was never confirmed will stay: none of them can be confirmed any more.",
            provider => provider.GetRequiredService<IOptions<AuthPurgeOptions>>()
                .Value.PurgeUnconfirmedAccountsEnabled);
    }
}
