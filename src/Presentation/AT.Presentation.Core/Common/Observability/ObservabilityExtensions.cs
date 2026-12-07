using System.Reflection;
using AppTemplate.Application.Core.Common.UseCases;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OpenTelemetry;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace AppTemplate.Presentation.Core.Common.Observability;

public static class ObservabilityExtensions
{
    public static IServiceCollection AddObservability(
        this IServiceCollection services,
        IConfiguration configuration,
        Assembly host,
        Action<TracerProviderBuilder>? tracing = null,
        Action<MeterProviderBuilder>? metrics = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(host);

        IConfigurationSection section = configuration.GetSection(OpenTelemetryOptions.SectionName);

        services.AddOptions<OpenTelemetryOptions>()
            .Bind(section)
            .ValidateOnStart();

        services.AddSingleton<IValidateOptions<OpenTelemetryOptions>>(new OpenTelemetryOptionsValidator(section));

        var telemetry = section.Get<OpenTelemetryOptions>() ?? new OpenTelemetryOptions();

        if (!telemetry.Enabled)
        {
            return services;
        }

        services.AddOpenTelemetry()
            .ConfigureResource(resource => DescribeTheHostUnlessTheStandardVariablesDo(resource, host))
            .WithTracing(builder =>
            {
                builder.AddHttpClientInstrumentation();

                builder.AddSource(UseCaseInstruments.Name);

                tracing?.Invoke(builder);
            })
            .WithMetrics(builder =>
            {
                builder.AddHttpClientInstrumentation();

                builder.AddMeter("System.Runtime");

                builder.AddMeter(UseCaseInstruments.Name);

                metrics?.Invoke(builder);
            })
            .WithLogging(configureBuilder: null, ExportWhatTheJsonConsoleWrites)
            .UseOtlpExporter();

        return services;
    }

    private static void DescribeTheHostUnlessTheStandardVariablesDo(ResourceBuilder resource, Assembly host) =>
        resource
            .AddService(
                serviceName: SimpleNameOf(host),
                serviceVersion: VersionOf(host),
                serviceInstanceId: Environment.MachineName)
            .AddEnvironmentVariableDetector();

    private static void ExportWhatTheJsonConsoleWrites(OpenTelemetryLoggerOptions options)
    {
        options.IncludeFormattedMessage = true;
        options.IncludeScopes = true;
    }

    private static string SimpleNameOf(Assembly host) =>
        host.GetName().Name
        ?? throw new ArgumentException("The host assembly has no simple name.", nameof(host));

    private static string? VersionOf(Assembly host)
    {
        string? informational = host
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;

        if (string.IsNullOrWhiteSpace(informational))
        {
            return host.GetName().Version?.ToString();
        }

        int metadata = informational.IndexOf('+', StringComparison.Ordinal);

        return metadata < 0 ? informational : informational[..metadata];
    }
}
