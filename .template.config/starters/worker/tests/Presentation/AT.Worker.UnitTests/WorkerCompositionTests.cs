using System.Diagnostics;
using System.Diagnostics.Metrics;
//#if (localAuth)
using Microsoft.Extensions.Configuration;
//#endif
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
//#if (localAuth)
using AppTemplate.Application.Auth.Features.Sessions.Ports.AccessTokens;
//#endif
using AppTemplate.Application.Core.Common.Localization;
using AppTemplate.Application.Core.Common.Ports;
//#if (localAuth)
using AppTemplate.Infrastructure.Auth;
using AppTemplate.Infrastructure.Auth.Features.Sessions.Configuration.Options;
//#endif
using AppTemplate.Infrastructure.Core.Common.Saving.Auditing;
using AppTemplate.Presentation.Core.Common.Jobs;
using AppTemplate.Worker.Common.Security;
using AppTemplate.Worker.UnitTests.TestSupport;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;
using Shouldly;
using Xunit;

namespace AppTemplate.Worker.UnitTests;

[Collection(WorkerHostCollectionDefinition.Name)]
public sealed class WorkerCompositionTests
{
    private const string _sqlSource =
        /*#if (sqlServer)
        "OpenTelemetry.Instrumentation.SqlClient";
        #else*/
        "Npgsql";
        //#endif

    [Fact]
    public void TheWorker_BuildsUnderDevelopmentsStrictValidation()
    {
        using var worker = WorkerHost.Build();

        worker.Services.GetRequiredService<IHostEnvironment>().IsDevelopment().ShouldBeTrue();
        worker.UseCases.ShouldNotBeEmpty();
    }

    [Fact]
    public async Task EveryUseCaseTheWorkerComposes_ResolvesInABackgroundScope()
    {
        using var worker = WorkerHost.Build();

        foreach (var useCase in worker.UseCases)
        {
            await using var scope = worker.Services.GetRequiredService<IServiceScopeFactory>().CreateBackgroundScope();

            scope.ServiceProvider.GetService(useCase).ShouldNotBeNull($"{useCase.Name} is registered and does not resolve.");
        }
    }

    //#if (localAuth)
    [Fact]
    public async Task TheWorker_StartsFromSettingsWithoutASigningKey_AndRefusesToIssueASession()
    {
        using var worker = WorkerHost.Build();

        ShippedSettings(worker.Services.GetRequiredService<IHostEnvironment>()).GetSection(JwtOptions.SectionName).Exists().ShouldBeFalse(
            "The worker runs the jobs and issues no session: a key that signs one, in its settings, would let " +
            "whoever compromises it forge tokens for the API.");
        worker.Services.GetServices<IValidateOptions<JwtOptions>>().ShouldBeEmpty(
            "The worker composes nothing that reads the Jwt section, so it starts without one.");
        Should.NotThrow(worker.Services.GetRequiredService<IStartupValidator>().Validate);

        await using var scope = worker.Services.GetRequiredService<IServiceScopeFactory>().CreateBackgroundScope();
        var refusal = await Should.ThrowAsync<NotSupportedException>(() => scope.ServiceProvider
            .GetRequiredService<IAccessTokenIssuer>()
            .IssueAsync(Guid.NewGuid(), Guid.NewGuid(), TestContext.Current.CancellationToken));
        refusal.Message.ShouldContain(nameof(AuthModule.AddSessionTokens));
    }

    //#endif
    [Fact]
    public async Task ABackgroundScope_HasNoCaller_AndRecordsNobody()
    {
        using var worker = WorkerHost.Build();

        await using var scope = worker.Services.GetRequiredService<IServiceScopeFactory>().CreateBackgroundScope();

        Should.Throw<NotSupportedException>(() => scope.ServiceProvider.GetRequiredService<ICurrentUser>().UserId);
        scope.ServiceProvider.GetRequiredService<IAuditActor>().UserId.ShouldBeNull();
    }

    [Fact]
    public async Task ABackgroundScope_WritesInTheConfiguredLanguage()
    {
        using var worker = WorkerHost.Build(new Dictionary<string, string?> { ["Localization:DefaultCulture"] = "fr" });

        await using var scope = worker.Services.GetRequiredService<IServiceScopeFactory>().CreateBackgroundScope();

        scope.ServiceProvider.GetRequiredService<ICurrentLanguage>().Tag.ShouldBe("fr");
    }

    [Fact]
    public void TheWorker_RunsTheJobs()
    {
        using var worker = WorkerHost.Build();

        JobsOf(worker).ShouldContain("MaintenanceBackgroundService");
    }

    [Fact]
    public void TheWorker_ServesNoHttp()
    {
        using var worker = WorkerHost.Build();

        worker.Host.Services.GetService<IServiceProviderIsService>()!
            .IsService(Type.GetType("Microsoft.AspNetCore.Hosting.Server.IServer, Microsoft.AspNetCore.Hosting.Server.Abstractions") ?? typeof(void))
            .ShouldBeFalse("The worker runs the jobs and serves nothing: a server in it is an HTTP surface no route needs.");
    }

    [Fact]
    public void ABackgroundServiceThatFails_StopsTheWorker_SoWhatRunsItStartsItAgain()
    {
        using var worker = WorkerHost.Build();

        worker.Services.GetRequiredService<IOptions<HostOptions>>().Value.BackgroundServiceExceptionBehavior
            .ShouldBe(BackgroundServiceExceptionBehavior.StopHost, "The worker serves no probe: its process ending is the only sign a loop died.");
    }

    [Fact]
    public void TheWorker_TracesItsSql_WhenTelemetryIsOn()
    {
        using var worker = WorkerHost.Build(new Dictionary<string, string?>
        {
            ["OpenTelemetry:Enabled"] = "true",
        });

        worker.Services.GetRequiredService<TracerProvider>();
        using var sql = new ActivitySource(_sqlSource);

        sql.HasListeners().ShouldBeTrue(
            "The worker's passes are mostly database work: the persistence module registers the " +
            "provider's instrumentation, so that no host has to repeat it.");


        worker.Services.GetRequiredService<MeterProvider>();

        using var meter = new Meter(_sqlSource);


        meter.CreateCounter<long>("probe").Enabled.ShouldBeTrue(

            "The persistence module registers the provider's meter as well, so that every host exports its "

            + "database metrics.");
    }

    [Fact]
    public void JobsSwitchedOff_LeaveTheWorkerWithNoLoop()
    {
        using var worker = WorkerHost.Build(new Dictionary<string, string?> { ["Jobs:Enabled"] = "false" });

        JobsOf(worker).ShouldBeEmpty();
    }

    //#if (localAuth)
    private static IConfiguration ShippedSettings(IHostEnvironment environment) =>
        new ConfigurationBuilder()
            .SetBasePath(environment.ContentRootPath)
            .AddJsonFile("appsettings.json", optional: false, reloadOnChange: false)
            .AddJsonFile($"appsettings.{environment.EnvironmentName}.json", optional: false, reloadOnChange: false)
            .Build();

    //#endif
    private static List<string> JobsOf(WorkerHost worker) =>
        [.. worker.Services.GetServices<IHostedService>()
            .Select(service => service.GetType())
            .Where(type => type.Assembly == typeof(WorkerCallerIdentity).Assembly)
            .Select(type => type.Name)];
}
