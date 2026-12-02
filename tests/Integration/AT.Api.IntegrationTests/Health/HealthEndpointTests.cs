using System.Globalization;
using System.Net;
using AppTemplate.Api.IntegrationTests.Infrastructure;
//#if (localAuth)
using AppTemplate.Infrastructure.Auth.Common.Contexts;
//#endif
using AppTemplate.Infrastructure.Persistence.Common.Contexts;
using AppTemplate.Presentation.Core.Http.Security;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Shouldly;
using Xunit;

namespace AppTemplate.Api.IntegrationTests.Health;

public sealed class HealthEndpointTests(ApiFixture fixture) : IntegrationTestBase(fixture)
{
    /*#if (localAuth)*/
    private static readonly string[] _registeredChecks = ["auth-database", "database", "shutdown"];
    /*#else
    private static readonly string[] _registeredChecks = ["database", "shutdown"];
    #endif*/

    [Fact]
    public async Task Liveness_IsAnonymousAndHealthy()
    {
        var client = CreateClient();

        using var response = await client.GetAsync(new Uri("/health", UriKind.Relative), TestToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync(TestToken)).ShouldBe("Healthy");
    }

    [Fact]
    public async Task Readiness_IsAnonymousAndHealthyAgainstTheRealDatabase()
    {
        var client = CreateClient();

        using var response = await client.GetAsync(new Uri("/health/ready", UriKind.Relative), TestToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync(TestToken)).ShouldBe("Healthy");
    }

    [Fact]
    public async Task Readiness_HasALimitOfItsOwn_ThatTheCallersTrafficNeverSpends()
    {
        const int permits = 2;
        using var host = HostWithLimits(permits);
        var client = host.CreateClient();
        client.DefaultRequestHeaders.Add(TestClientAddressStartupFilter.HeaderName, "10.250.3.1");
        var callerRoute = new Uri("/api/v1/no-such-route", UriKind.Relative);
        var readiness = new Uri("/health/ready", UriKind.Relative);

        for (int request = 1; request <= permits; request++)
        {
            using var spent = await client.GetAsync(callerRoute, TestToken);
            spent.StatusCode.ShouldNotBe(HttpStatusCode.TooManyRequests);
        }

        using var callerRefused = await client.GetAsync(callerRoute, TestToken);
        callerRefused.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);

        for (int request = 1; request <= permits; request++)
        {
            using var ready = await client.GetAsync(readiness, TestToken);
            ready.StatusCode.ShouldBe(
                HttpStatusCode.OK,
                "behind a NAT the probes share the callers' address, so the callers' traffic must never take an instance out of rotation.");
        }

        using var readinessRefused = await client.GetAsync(readiness, TestToken);
        readinessRefused.StatusCode.ShouldBe(
            HttpStatusCode.TooManyRequests,
            "each call queries the database, so readiness keeps a limit of its own.");

        using var liveness = await client.GetAsync(new Uri("/health", UriKind.Relative), TestToken);
        liveness.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public void Readiness_CoversTheDatabaseAndTheShutdownSignal() =>
        ReadyCheckNames().ShouldBe(_registeredChecks, ignoreOrder: true);

    [Fact]
    public void Liveness_RunsNoChecks()
    {
        Registrations()
            .Select(registration => registration.Name)
            .ShouldBe(_registeredChecks, ignoreOrder: true);
    }

    [Fact]
    public async Task BothFeatureSchemasWereMigrated()
    {
        var schemas = await Database.QueryAsync(DatabaseServer.SchemasSql, TestToken);

        schemas.ShouldContain(AppDbContext.PlatformSchema);
        //#if (localAuth)
        schemas.ShouldContain(AuthDbContext.IdentitySchema);
        //#endif
    }

    [Fact]
    public async Task EachContextHasAMigrationsHistoryOfItsOwn()
    {
        var histories = await Database.QueryAsync(
            DatabaseServer.HistorySchemasSql(AppDbContext.MigrationsHistoryTableName),
            TestToken);

        /*#if (localAuth)*/
        histories.ShouldBe([AuthDbContext.MigrationsHistorySchema, AppDbContext.MigrationsHistorySchema]);
        /*#else
        histories.ShouldBe([AppDbContext.MigrationsHistorySchema]);
        #endif*/
    }

    private IEnumerable<HealthCheckRegistration> Registrations() =>
        Fixture.Factory.Services
            .GetRequiredService<IOptions<HealthCheckServiceOptions>>()
            .Value
            .Registrations;

    private List<string> ReadyCheckNames() =>
        [.. Registrations()
            .Where(registration => registration.Tags.Contains("ready"))
            .Select(registration => registration.Name)];

    private WebApplicationFactory<Program> HostWithLimits(int permits) =>
        Fixture.Factory.WithWebHostBuilder(builder => builder
            .UseSetting(
                $"{RateLimitingOptions.SectionName}:{nameof(RateLimitingOptions.GlobalPermitLimit)}",
                permits.ToString(CultureInfo.InvariantCulture))
            .UseSetting(
                $"{RateLimitingOptions.SectionName}:{nameof(RateLimitingOptions.ReadinessPermitLimit)}",
                permits.ToString(CultureInfo.InvariantCulture)));
}
