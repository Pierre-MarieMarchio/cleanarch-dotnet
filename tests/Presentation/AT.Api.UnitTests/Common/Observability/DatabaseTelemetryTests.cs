using System.Diagnostics;
using System.Diagnostics.Metrics;
using AppTemplate.Api.Common.Observability;
using AppTemplate.Infrastructure.Core.Common.Contexts;
using AppTemplate.Infrastructure.Persistence;
using AppTemplate.Presentation.Core.Common.Observability;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;
using Shouldly;
using Xunit;

namespace AppTemplate.Api.UnitTests.Common.Observability;

public sealed class DatabaseTelemetryTests
{
    private const string _sqlSource =
        /*#if (sqlServer)
        "OpenTelemetry.Instrumentation.SqlClient";
        #else*/
        "Npgsql";
    //#endif

    [Fact]
    public void TheApi_TracesItsSql_WhenTelemetryIsOn()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [$"{OpenTelemetryOptions.SectionName}:{nameof(OpenTelemetryOptions.Enabled)}"] = "true",
                ["ConnectionStrings:Default"] = DatabaseProvider.DesignTimeConnectionString,
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddApiObservability(configuration);
        services.AddPersistenceModule(configuration);

        using var provider = services.BuildServiceProvider();
        provider.GetRequiredService<TracerProvider>();
        using var sql = new ActivitySource(_sqlSource);

        sql.HasListeners().ShouldBeTrue(
            "The persistence module registers the provider's instrumentation, so that no host has to repeat it.");

        provider.GetRequiredService<MeterProvider>();
        using var meter = new Meter(_sqlSource);

        meter.CreateCounter<long>("probe").Enabled.ShouldBeTrue(
            "The persistence module registers the provider's meter as well, so that every host exports its "
            + "database metrics.");
    }
}
