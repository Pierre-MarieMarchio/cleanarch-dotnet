//#if (localAuth)
using AppTemplate.Api.Features.Auth.Jobs;
//#endif
using AppTemplate.Api.Features.Maintenance.Jobs;
using AppTemplate.Api.UnitTests.Features.BackgroundJobs.Jobs;
//#if (localAuth)
using AppTemplate.Application.Auth.Features.Accounts.UseCases.Commands.PurgeExpiredPendingRegistrations;
using AppTemplate.Application.Auth.Features.Accounts.UseCases.Commands.PurgeUnconfirmedAccounts;
using AppTemplate.Application.Auth.Features.SecurityEvents.UseCases.Commands.PurgeExpiredSecurityEvents;
using AppTemplate.Application.Auth.Features.Sessions.UseCases.Commands.PurgeExpiredRefreshTokens;
//#endif
using AppTemplate.Application.Core.Common.Results;
using AppTemplate.Application.Core.Features.Maintenance.UseCases.Commands.PurgeExpiredIdempotencyKeys;
using AppTemplate.Presentation.Core.Common.Jobs;
using Mediator;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace AppTemplate.Api.UnitTests.Features.Maintenance.Jobs;

internal static class MaintenanceJobsHarness
{
    internal static MaintenanceBackgroundService Create(
        ICommandHandler<PurgeExpiredIdempotencyKeysCommand, Result<int>> idempotency,
        //#if (localAuth)
        ICommandHandler<PurgeExpiredRefreshTokensCommand, Result<int>> refreshTokens,
        ICommandHandler<PurgeExpiredSecurityEventsCommand, Result<int>> securityEvents,
        //#endif
        JobsMaintenanceOptions options,
        //#if (localAuth)
        bool refreshTokensEnabled = true,
        bool securityEventsEnabled = true,
        //#endif
        ILogger<MaintenanceBackgroundService>? logger = null) =>
        Build(
            idempotency,
            options,
            logger,
            services =>
            {
                //#if (localAuth)
                services.AddScoped(_ => refreshTokens);
                services.AddScoped(_ => securityEvents);
                services.AddSingleton(Options.Create(new AuthPurgeOptions
                {
                    PurgeExpiredRefreshTokensEnabled = refreshTokensEnabled,
                    PurgeExpiredSecurityEventsEnabled = securityEventsEnabled,
                    PurgeExpiredPendingRegistrationsEnabled = false,
                    PurgeUnconfirmedAccountsEnabled = false,
                }));
                //#endif
            });
    //#if (localAuth)

    internal static MaintenanceBackgroundService CreateWithRegistrationPurges(
        ICommandHandler<PurgeExpiredIdempotencyKeysCommand, Result<int>> idempotency,
        ICommandHandler<PurgeExpiredPendingRegistrationsCommand, Result<int>> pendingRegistrations,
        ICommandHandler<PurgeUnconfirmedAccountsCommand, Result<int>> unconfirmedAccounts,
        JobsMaintenanceOptions options,
        bool registrationPurgesEnabled) =>
        Build(
            idempotency,
            options,
            logger: null,
            services =>
            {
                services.AddScoped(_ => pendingRegistrations);
                services.AddScoped(_ => unconfirmedAccounts);
                services.AddSingleton(Options.Create(new AuthPurgeOptions
                {
                    PurgeExpiredRefreshTokensEnabled = false,
                    PurgeExpiredSecurityEventsEnabled = false,
                    PurgeExpiredPendingRegistrationsEnabled = registrationPurgesEnabled,
                    PurgeUnconfirmedAccountsEnabled = registrationPurgesEnabled,
                }));
            });
    //#endif

    private static MaintenanceBackgroundService Build(
        ICommandHandler<PurgeExpiredIdempotencyKeysCommand, Result<int>> idempotency,
        JobsMaintenanceOptions options,
        ILogger<MaintenanceBackgroundService>? logger,
        Action<IServiceCollection> addAuthenticationPurges)
    {
        var configuration = new ConfigurationBuilder().Build();

        var services = new ServiceCollection();
        services.AddBackgroundScope();
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<ISender, RoutingSender>();
        services.AddScoped(_ => idempotency);
        new MaintenanceJobs().Add(services, configuration);
        //#if (localAuth)
        new AuthJobs().Add(services, configuration);
        //#endif
        services.AddSingleton(Options.Create(options));
        addAuthenticationPurges(services);
        services.AddSingleton(logger ?? NullLogger<MaintenanceBackgroundService>.Instance);

        var provider = services.BuildServiceProvider();

        return provider.GetServices<IHostedService>().OfType<MaintenanceBackgroundService>().Single();
    }

}
