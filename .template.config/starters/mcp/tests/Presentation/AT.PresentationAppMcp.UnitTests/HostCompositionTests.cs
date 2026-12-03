//#if (!sqlite)
using System.Diagnostics;
using System.Diagnostics.Metrics;
//#endif
using System.Reflection;
//#if (localAuth)
using AppTemplate.Application.Auth.Features.Sessions.Ports.AccessTokens;
//#endif
using AppTemplate.Application.Core.Common.Ports;
//#if (localAuth)
using AppTemplate.Infrastructure.Auth;
using AppTemplate.Infrastructure.Auth.Features.Sessions.Configuration.Options;
//#endif
using AppTemplate.PresentationAppMcp.UnitTests.TestSupport;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
//#if (localAuth)
using Microsoft.Extensions.Options;
//#endif
using ModelContextProtocol.Server;
//#if (!sqlite)
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;
//#endif
using Shouldly;
using Xunit;

namespace AppTemplate.PresentationAppMcp.UnitTests;

public sealed class HostCompositionTests
{
    //#if (!sqlite)
    private const string _sqlSource =
        /*#if (sqlServer)
        "OpenTelemetry.Instrumentation.SqlClient";
        #else*/
        "Npgsql";
        //#endif

    //#endif
    [Fact]
    public async Task TheHostContainer_BuildsUnderDevelopmentsStrictValidation()
    {
        await using var host = new McpHost();
        using var request = host.Services.CreateScope();

        request.ServiceProvider.GetRequiredService<ICurrentUser>().UserId.ShouldBeNull(
            "Outside a request there is no caller, and a use case refuses to guess one.");
    }

    //#if (localAuth)
    [Fact]
    public async Task TheHost_StartsFromSettingsWithoutASigningKey_AndRefusesToIssueASession()
    {
        await using var host = new McpHost();
        await using var request = host.Services.CreateAsyncScope();

        ShippedSettings(host.Services.GetRequiredService<IHostEnvironment>()).GetSection(JwtOptions.SectionName).Exists().ShouldBeFalse(
            "The server checks access keys and issues no session: a key that signs one, in its settings, would let " +
            "whoever compromises it forge tokens for the API.");
        host.Services.GetServices<IValidateOptions<JwtOptions>>().ShouldBeEmpty(
            "The server composes nothing that reads the Jwt section, so it starts without one.");
        var refusal = await Should.ThrowAsync<NotSupportedException>(() => request.ServiceProvider
            .GetRequiredService<IAccessTokenIssuer>()
            .IssueAsync(Guid.NewGuid(), Guid.NewGuid(), TestContext.Current.CancellationToken));
        refusal.Message.ShouldContain(nameof(AuthModule.AddSessionTokens));
    }

    //#endif
    [Fact]
    public async Task TheHostUnderTest_ReadsNoUserSecrets()
    {
        await using var host = new McpHost();

        ((IConfigurationRoot)host.Services.GetRequiredService<IConfiguration>()).Providers
            .OfType<JsonConfigurationProvider>()
            .Where(provider => provider.Source.Path == "secrets.json")
            .ShouldBeEmpty("Under test, the host reads the settings its test gives, never the developer's own dotnet user-secrets, which would make the outcome depend on the machine.");
    }

    [Fact]
    public async Task EveryUseCaseTheHostComposes_ResolvesInARequestScope()
    {
        await using var host = new McpHost();
        using var request = host.Services.CreateScope();

        foreach (var useCase in host.UseCases)
        {
            request.ServiceProvider.GetService(useCase).ShouldNotBeNull($"{useCase.Name} is registered and does not resolve.");
        }
    }

    //#if (!sqlite)
    [Fact]
    public async Task TheHost_TracesItsSql_WhenTelemetryIsOn()
    {
        await using var host = new McpHost(settings: new Dictionary<string, string?>
        {
            ["OpenTelemetry:Enabled"] = "true",
        });

        host.Services.GetRequiredService<TracerProvider>();
        using var sql = new ActivitySource(_sqlSource);

        sql.HasListeners().ShouldBeTrue(
            "The persistence module registers the provider's instrumentation, so that no host has to repeat it.");


        host.Services.GetRequiredService<MeterProvider>();

        using var meter = new Meter(_sqlSource);


        meter.CreateCounter<long>("probe").Enabled.ShouldBeTrue(

            "The persistence module registers the provider's meter as well, so that every host exports its "

            + "database metrics.");
    }

    //#endif
    [Fact]
    public async Task EveryToolType_ResolvesTheUseCasesItCalls()
    {
        await using var host = new McpHost();
        using var request = host.Services.CreateScope();
        Type[] toolTypes = [.. typeof(Program).Assembly.GetTypes().Where(type => type.GetCustomAttribute<McpServerToolTypeAttribute>() is not null)];

        foreach (var toolType in toolTypes)
        {
            ActivatorUtilities.CreateInstance(request.ServiceProvider, toolType).ShouldNotBeNull(
                $"{toolType.Name} declares tools whose use cases this host does not compose.");
        }

        toolTypes
            .SelectMany(type => type.GetMethods())
            .Select(method => method.GetCustomAttribute<McpServerToolAttribute>()?.Name)
            .OfType<string>()
            .ShouldBe(ToolCatalogue.Names, ignoreOrder: true, "Each tool is declared by hand, and the catalogue the tests read lists it.");
    }

    [Fact]
    public async Task TheHost_RunsNoJobOfItsOwn()
    {
        await using var host = new McpHost();

        host.Services.GetServices<IHostedService>()
            .Select(service => service.GetType())
            .Where(type => type.Assembly.GetName().Name!.StartsWith("AppTemplate.", StringComparison.Ordinal))
            .Where(type => type.Namespace?.EndsWith(".Jobs", StringComparison.Ordinal) == true)
            .ShouldBeEmpty("Jobs, the hosted services under a Jobs folder, run in one host under a lease; a second host that ran them too would run every pass twice.");
    }
    //#if (localAuth)

    private static IConfiguration ShippedSettings(IHostEnvironment environment) =>
        new ConfigurationBuilder()
            .SetBasePath(environment.ContentRootPath)
            .AddJsonFile("appsettings.json", optional: false, reloadOnChange: false)
            .AddJsonFile($"appsettings.{environment.EnvironmentName}.json", optional: false, reloadOnChange: false)
            .Build();
    //#endif
}
