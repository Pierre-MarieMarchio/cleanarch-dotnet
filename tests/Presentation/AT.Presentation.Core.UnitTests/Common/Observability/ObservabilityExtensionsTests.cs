using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using AppTemplate.Presentation.Core.Common.Observability;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OpenTelemetry;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Shouldly;
using Xunit;

namespace AppTemplate.Presentation.Core.UnitTests.Common.Observability;

public sealed class ObservabilityExtensionsTests
{
    private const string _unreachableCollector = "http://127.0.0.1:9";

    private const string _forgedPath = "/a\r\nFORGED";

    private const string _serviceNameAttribute = "service.name";

    [Fact]
    public void Disabled_RegistersNoExporter_EvenWithAnEndpointInTheStandardVariables()
    {
        using ServiceProvider provider = Compose(enabled: false);

        provider.GetRequiredService<IOptions<OpenTelemetryOptions>>().Value.Enabled.ShouldBeFalse();
        provider.GetServices<IValidateOptions<OpenTelemetryOptions>>().ShouldNotBeEmpty();

        provider.GetService<MeterProvider>().ShouldBeNull();
        provider.GetService<TracerProvider>().ShouldBeNull();
        provider.GetService<LoggerProvider>().ShouldBeNull();
        provider.GetServices<ILoggerProvider>().OfType<OpenTelemetryLoggerProvider>().ShouldBeEmpty();
    }

    [Fact]
    public void Enabled_BuildsBothPipelines()
    {
        using ServiceProvider provider = Compose(enabled: true);

        provider.GetRequiredService<MeterProvider>().ShouldNotBeNull();
        provider.GetRequiredService<TracerProvider>().ShouldNotBeNull();
    }

    [Fact]
    public void Enabled_BuildsTheLogPipeline_AndHooksItToTheLoggingSystem()
    {
        using ServiceProvider provider = Compose(enabled: true);

        provider.GetRequiredService<LoggerProvider>().ShouldNotBeNull();
        provider.GetServices<ILoggerProvider>().OfType<OpenTelemetryLoggerProvider>().ShouldHaveSingleItem();
    }

    [Fact]
    public void TheExportedLogs_CarryTheFormattedMessageAndTheScopes_AndTheValuesAsAttributes()
    {
        var records = new List<ExportedLog>();

        using ServiceProvider provider = Compose(enabled: true, capture: records);

        ILogger logger = provider.GetRequiredService<ILoggerFactory>().CreateLogger("Probe");

        using (logger.BeginScope("Tenant {Tenant}", "north"))
        {
            if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation("Reached {Path}", _forgedPath);
            }
        }

        ExportedLog exported = records.ShouldHaveSingleItem();

        exported.FormattedMessage.ShouldBe($"Reached {_forgedPath}");
        exported.Attributes.ShouldContain(new KeyValuePair<string, object?>("Path", _forgedPath));
        exported.Scopes.ShouldContain(new KeyValuePair<string, object?>("Tenant", "north"));
    }

    [Fact]
    public void TheServiceName_IsTheNameOfTheAssemblyTheCallerNamed()
    {
        Assembly caller = typeof(ObservabilityExtensionsTests).Assembly;
        Assembly other = typeof(OpenTelemetryOptions).Assembly;

        using ServiceProvider provider = Compose(enabled: true, host: caller);
        using ServiceProvider otherProvider = Compose(enabled: true, host: other);

        ServiceNameOf(provider).ShouldBe(caller.GetName().Name);
        ServiceNameOf(otherProvider).ShouldBe(other.GetName().Name);
    }

    [Fact]
    public void TheStandardVariables_OverrideTheServiceNameAndTheInstanceTheHostDefaultsTo()
    {
        const string serviceName = "checkout-eu-west-1";
        const string instance = "checkout-7f9c";

        using ServiceProvider provider = Compose(
            enabled: true,
            variables: new()
            {
                ["OTEL_SERVICE_NAME"] = serviceName,
                ["OTEL_RESOURCE_ATTRIBUTES"] = $"service.instance.id={instance}",
            });

        AttributeOf(provider, _serviceNameAttribute).ShouldBe(serviceName);
        AttributeOf(provider, "service.instance.id").ShouldBe(instance);
    }

    [Fact]
    public void TheSampler_IsTheOneTheStandardVariablesName()
    {
        string source = $"Probe.{Guid.NewGuid():N}";

        using ServiceProvider provider = Compose(
            enabled: true,
            variables: new() { ["OTEL_TRACES_SAMPLER"] = "traceidratio", ["OTEL_TRACES_SAMPLER_ARG"] = "0" },
            source: source);
        provider.GetRequiredService<TracerProvider>();

        using var probe = new ActivitySource(source);
        using Activity? activity = probe.StartActivity("unsampled");

        (activity?.Recorded ?? false).ShouldBeFalse();
    }

    [Fact]
    public async Task TheExporter_SendsToTheEndpointWithTheProtocolTheStandardVariablesName()
    {
        string source = $"Probe.{Guid.NewGuid():N}";
        string collector = $"http://127.0.0.1:{FreePort()}/";

        using var listener = new HttpListener();
        listener.Prefixes.Add(collector);
        listener.Start();

        using ServiceProvider provider = Compose(
            enabled: true,
            variables: new()
            {
                ["OTEL_EXPORTER_OTLP_ENDPOINT"] = collector.TrimEnd('/'),
                ["OTEL_EXPORTER_OTLP_PROTOCOL"] = "http/protobuf",
            },
            source: source);
        TracerProvider tracer = provider.GetRequiredService<TracerProvider>();

        using (var probe = new ActivitySource(source))
        {
            probe.StartActivity("sampled")?.Dispose();
        }

        Task<HttpListenerContext> received = listener.GetContextAsync();
        Task<bool> flushed = Task.Run(() => tracer.ForceFlush());

        HttpListenerContext request = await received.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        (string Method, string Path, string? ContentType) sent =
            (request.Request.HttpMethod, request.Request.Url!.AbsolutePath, request.Request.ContentType);
        request.Response.Close();

        sent.Method.ShouldBe("POST");
        sent.Path.ShouldBe("/v1/traces");
        sent.ContentType.ShouldBe("application/x-protobuf");
        (await flushed).ShouldBeTrue();
    }

    private static int FreePort()
    {
        using var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();

        return ((IPEndPoint)probe.LocalEndpoint).Port;
    }

    private static object? ServiceNameOf(ServiceProvider provider) =>
        AttributeOf(provider, _serviceNameAttribute);

    private static object? AttributeOf(ServiceProvider provider, string key)
    {
        Resource resource = provider.GetRequiredService<TracerProvider>().GetResource();

        return resource.Attributes
            .Single(attribute => attribute.Key == key)
            .Value;
    }

    private static ServiceProvider Compose(
        bool enabled,
        Assembly? host = null,
        Dictionary<string, string?>? variables = null,
        string? source = null,
        List<ExportedLog>? capture = null)
    {
        var settings = new Dictionary<string, string?>(variables ?? [])
        {
            [$"{OpenTelemetryOptions.SectionName}:{nameof(OpenTelemetryOptions.Enabled)}"] = enabled ? "true" : "false",
        };
        settings.TryAdd("OTEL_EXPORTER_OTLP_ENDPOINT", _unreachableCollector);

        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(settings)
            .Build();

        var services = new ServiceCollection();
        services.AddSingleton(configuration);
        services.AddLogging();

        if (capture is not null)
        {
            services.ConfigureOpenTelemetryLoggerProvider(
                builder => builder.AddProcessor(new CapturingProcessor(capture)));
        }

        services.AddObservability(
            configuration,
            host ?? typeof(ObservabilityExtensionsTests).Assembly,
            tracing: source is null ? null : builder => builder.AddSource(source));

        return services.BuildServiceProvider();
    }

    private sealed record ExportedLog(
        string? FormattedMessage,
        IReadOnlyList<KeyValuePair<string, object?>> Attributes,
        IReadOnlyList<KeyValuePair<string, object?>> Scopes);

    private sealed class CapturingProcessor(List<ExportedLog> records) : BaseProcessor<LogRecord>
    {
        public override void OnEnd(LogRecord data)
        {
            var scopes = new List<KeyValuePair<string, object?>>();

            data.ForEachScope(
                static (scope, list) =>
                {
                    foreach (KeyValuePair<string, object?> pair in scope)
                    {
                        list.Add(pair);
                    }
                },
                scopes);

            records.Add(new ExportedLog(
                data.FormattedMessage,
                data.Attributes?.ToList() ?? [],
                scopes));
        }
    }
}
