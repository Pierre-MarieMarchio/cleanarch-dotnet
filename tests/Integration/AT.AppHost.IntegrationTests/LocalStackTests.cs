using System.Net;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Dotnet;
using Aspire.Hosting.Testing;
using Shouldly;
using Xunit;

namespace AppTemplate.AppHost.IntegrationTests;

public sealed class LocalStackTests
{
    private static readonly TimeSpan _startLimitWithColdImageBuilds = TimeSpan.FromMinutes(15);

    [Fact]
    public async Task EveryResourceOfTheStack_StartsAndPassesItsHealthChecks_OrCompletesWhereItRunsOnce_AndTheApiAnswersItsHealthEndpoint()
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        limit.CancelAfter(_startLimitWithColdImageBuilds);

        var builder = await DistributedApplicationTestingBuilder.CreateAsync(
            typeof(AppHostModule),
            [.. Secrets()],
            static (options, _) => options.DisableDashboard = true,
            limit.Token);
        StartFromEmptyVolumes(builder);

        await using var app = await builder.BuildAsync(limit.Token);
        await app.StartAsync(limit.Token);

        var started = builder.Resources.Where(static resource => resource is DotnetProjectResource or ContainerResource).ToList();
        started.ShouldNotBeEmpty("the app host declares the API or the worker in every shape; a stack of nothing is broken.");

        var runOnce = started
            .SelectMany(static resource => resource.Annotations.OfType<WaitAnnotation>())
            .Where(static wait => wait.WaitType == WaitType.WaitForCompletion)
            .Select(static wait => wait.Resource)
            .ToHashSet();

        foreach (var resource in started)
        {
            if (runOnce.Contains(resource))
            {
                var finished = await app.ResourceNotifications.WaitForResourceAsync(
                    resource.Name, static update => KnownResourceStates.TerminalStates.Contains(update.Snapshot.State?.Text), limit.Token);
                finished.Snapshot.ExitCode.ShouldBe(0, $"{resource.Name} runs once before the resources that wait for it, which start only when it succeeds.");
            }
            else if (resource.Annotations.OfType<HealthCheckAnnotation>().Any())
            {
                await app.ResourceNotifications.WaitForResourceHealthyAsync(resource.Name, limit.Token);
            }
            else
            {
                await app.ResourceNotifications.WaitForResourceAsync(resource.Name, KnownResourceStates.Running, limit.Token);
            }
        }
        //#if (api)

        using var client = app.CreateHttpClient("api", "http");
        using var response = await client.GetAsync(new Uri("/health", UriKind.Relative), limit.Token);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        //#endif
    }

    private static void StartFromEmptyVolumes(IDistributedApplicationTestingBuilder builder)
    {
        foreach (var container in builder.Resources.OfType<ContainerResource>())
        {
            foreach (var volume in container.Annotations.OfType<ContainerMountAnnotation>().Where(static mount => mount.Type == ContainerMountType.Volume).ToList())
            {
                container.Annotations.Remove(volume);
            }
        }
    }

    private static IEnumerable<string> Secrets()
    {
        string[] secrets =
        [
            "db-password",
            //#if (files)
            "storage-secret-access-key",
            //#endif
            //#if (localAuth)
            "jwt-key",
            "seed-admin-password",
            //#endif
        ];

        foreach (string secret in secrets)
        {
            yield return $"--Parameters:{secret}=Aa1-{Guid.NewGuid():N}{Guid.NewGuid():N}";
        }
        /*#if (externalAuth)

        yield return "--Parameters:external-auth-authority=https://identity.example.com/";
        yield return "--Parameters:external-auth-audience=api";
        #endif*/
    }
}
