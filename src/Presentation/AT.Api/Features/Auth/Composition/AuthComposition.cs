using AppTemplate.Api.Common.Hosting;
using AppTemplate.Api.Features.Auth.Configuration.Options;
//#if (!jobsWorker)
using AppTemplate.Api.Features.Auth.Jobs;
//#endif
using AppTemplate.Application.Auth;
//#if (anyFeature)
using AppTemplate.Application.Core.Common.Ports;
//#endif
using AppTemplate.Infrastructure.Auth;
using AppTemplate.Infrastructure.Auth.Common.Contexts;
using AppTemplate.Infrastructure.Auth.Features.Accounts.Configuration.Seeding;
using AppTemplate.Infrastructure.Auth.Features.SecurityEvents.Adapters.Providers;
using AppTemplate.Presentation.Core.Common.Email;
using AppTemplate.Presentation.Core.Common.Security;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace AppTemplate.Api.Features.Auth.Composition;

internal static class AuthComposition
{
    internal static IServiceCollection AddAuthFeature(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddAuthApplication();

        services.AddScoped<ISecurityEventOriginProvider, HttpContextSecurityEventOriginProvider>();

        services.AddAccountsCore(configuration);
        services.AddSessionTokens(configuration);
        services.AddSessionBearer();
        services.AddBackgroundEmailSender();
        services.AddApiCurrentSession();
        //#if (!jobsWorker)
        services.AddAuthMaintenanceJobs(configuration);
        //#endif
        //#if (browserSessions)

        services.AddBrowserSessionDocumentation();
        //#endif

        //#if (anyFeature)
        services.AddScoped<IUserAccountDirectory, AccountUserAccountDirectory>();
        //#endif

        services.AddHealthChecks()
            .AddDbContextCheck<AuthDbContext>(name: "auth-database", tags: [HealthEndpoints.ReadyTag]);

        services.AddAuthorizationBuilder()
            .AddPolicy(AuthorizationPolicies.Administrator, policy => policy.RequireRole(IdentityRoles.Administrator));

        services.AddDevelopmentDatabaseStep("identity", async (provider, cancellationToken) =>
        {
            await provider.GetRequiredService<AuthDbContext>().Database.MigrateAsync(cancellationToken);
            await provider.GetRequiredService<IIdentitySeeder>().SeedAsync(cancellationToken);
        });

        return services;
    }

    private static void AddSessionBearer(this IServiceCollection services)
    {
        services.AddAuthentication(options =>
        {
            options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
            options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
            options.DefaultScheme = JwtBearerDefaults.AuthenticationScheme;
        }).AddJwtBearer();

        services.AddSingleton<IConfigureOptions<JwtBearerOptions>, ConfigureJwtBearerOptions>();
    }
}
