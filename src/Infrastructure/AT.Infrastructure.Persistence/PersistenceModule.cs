using AppTemplate.Application.Core.Common.Idempotency;
using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Infrastructure.Core;
using AppTemplate.Infrastructure.Core.Common.Contexts;
using AppTemplate.Infrastructure.Core.Common.Options;
using AppTemplate.Infrastructure.Core.Common.Saving;
using AppTemplate.Infrastructure.Persistence.Common.Contexts;
using AppTemplate.Infrastructure.Persistence.Common.Idempotency;
using AppTemplate.Infrastructure.Persistence.Common.Leases;
//#if (anyFeature)
using AppTemplate.Infrastructure.Persistence.Features.OrphanedUserData.Adapters.Policies;
//#endif
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
//#if (postgreSql)
using Npgsql;
//#endif
//#if (!sqlite)
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;
//#endif

namespace AppTemplate.Infrastructure.Persistence;

public static class PersistenceModule
{
    //#if (reminders)
    public const string RemindersMeterName = "AppTemplate.Reminders";

    //#endif
    public static IServiceCollection AddPersistenceModule(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        string connectionString = DefaultConnectionString.Require(configuration);

        AddDatabaseOptions(services, configuration);
        AddSharedServices(services);
        //#if (anyFeature)
        AddOrphanedUserDataFeature(services);
        //#endif
        AddIdempotencyFeature(services, configuration);
        AddContext(services, connectionString);
        AddContextFactory(services);
        //#if (!sqlite)
        AddDatabaseTelemetry(services);
        //#endif

        return services.AddAdapters(typeof(PersistenceModule).Assembly);
    }

    private static void AddDatabaseOptions(IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<DatabaseOptions>()
            .Bind(configuration.GetSection(DatabaseOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<DatabaseOptions>, DatabaseOptionsValidator>();
    }

    private static void AddSharedServices(IServiceCollection services)
    {
        services.AddSystemClock();

        services.TryAddSingleton<ILeaderLease, LeaderLease>();

        services.AddContextUnitOfWork<AppDbContext>();
        services.AddSavingInterceptors();

        services.TryAddScoped<IUnitOfWork>(
            provider => provider.GetRequiredService<IContextUnitOfWork<AppDbContext>>());
    }

    //#if (anyFeature)
    private static void AddOrphanedUserDataFeature(IServiceCollection services) =>
        services.AddScoped<IUserDataErasurePolicy, SharedAuthorErasurePolicy<AppDbContext>>();

    //#endif
    private static void AddIdempotencyFeature(IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<IdempotencyPurgeOptions>()
            .Bind(configuration.GetSection(IdempotencyPurgeOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<IdempotencyPurgeOptions>, IdempotencyPurgeOptionsValidator>();

        services.TryAddScoped<IIdempotencyStore, IdempotencyStore>();
    }

    private static void AddContext(IServiceCollection services, string connectionString)
    {
        services.AddDbContext<AppDbContext>((serviceProvider, options) =>
        {
            var database = serviceProvider.GetRequiredService<IOptions<DatabaseOptions>>().Value;

            options
                .UseAggregateFlushing(serviceProvider)
                .UseAuditStamping(serviceProvider)
                .UseDomainEventDispatch(serviceProvider)
                .UseDatabase(connectionString, database, AppDbContext.Migrations);
        });
    }

    private static void AddContextFactory(IServiceCollection services) => services.AddDbContextFactory<AppDbContext>(lifetime: ServiceLifetime.Scoped);
    //#if (!sqlite)

    private static void AddDatabaseTelemetry(IServiceCollection services)
    {
        /*#if (sqlServer)
        services.ConfigureOpenTelemetryTracerProvider((_, tracing) => tracing.AddSqlClientInstrumentation());

        services.ConfigureOpenTelemetryMeterProvider((_, metrics) => metrics.AddSqlClientInstrumentation());
        #else*/
        services.ConfigureOpenTelemetryTracerProvider((_, tracing) => tracing.AddNpgsql());

        services.ConfigureOpenTelemetryMeterProvider((_, metrics) => metrics.AddMeter("Npgsql"));
        //#endif
    }
    //#endif
}
