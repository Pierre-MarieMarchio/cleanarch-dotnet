using System.Reflection;
using AppTemplate.Api.Common.Jobs;
using AppTemplate.Presentation.Core.Common.Jobs;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AppTemplate.Api.Features.BackgroundJobs.Jobs;

public static class BackgroundJobsModule
{
    public static IServiceCollection AddBackgroundJobs(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        var role = configuration.GetSection(JobsOptions.SectionName).Get<JobsOptions>()
            ?? new JobsOptions();

        services.AddOptions<JobsOptions>()
            .Bind(configuration.GetSection(JobsOptions.SectionName));

        if (!role.Enabled)
        {
            return services;
        }

        services.AddBackgroundScope();
        services.TryAddSingleton(TimeProvider.System);

        foreach (var jobs in FeatureJobsIn(typeof(BackgroundJobsModule).Assembly))
        {
            jobs.Add(services, configuration);
        }

        services.AddBackgroundJobsTelemetry();

        return services;
    }

    private static IEnumerable<IFeatureJobs> FeatureJobsIn(Assembly host) =>
        host.GetTypes()
            .Where(type => type is { IsClass: true, IsAbstract: false } && typeof(IFeatureJobs).IsAssignableFrom(type))
            .OrderBy(type => type.FullName, StringComparer.Ordinal)
            .Select(type => (IFeatureJobs)Activator.CreateInstance(type)!);
}
