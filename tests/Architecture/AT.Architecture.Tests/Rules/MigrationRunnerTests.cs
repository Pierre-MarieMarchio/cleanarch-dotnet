using System.Text.RegularExpressions;
using AppTemplate.Architecture.Tests.Fixtures;
using Shouldly;
using Xunit;

namespace AppTemplate.Architecture.Tests.Rules;

public sealed class MigrationRunnerTests
{
    internal const string MigrateStage = "migrate";

    internal const string RunnerName = "^migrate(-|$)";

    private static readonly Regex _runnerName = new(RunnerName, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    [Fact]
    public void TheMigrationRunners_AloneBearTheNameTheReleasesLeaveOut()
    {
        var built = ComposeServices.Read().Where(service => service.IsBuilt).ToList();

        built.Where(service => service.Target == MigrateStage && !_runnerName.IsMatch(service.Name)).Select(service => service.Name).ShouldBeEmpty(
            "A service built from the Dockerfile's migrate stage runs a migration bundle once, for the local stack; the releases leave out each service "
            + $"whose name matches {RunnerName}, so name it migrate or migrate-<context>, or a release publishes it as an image.");
        built.Where(service => service.Target != MigrateStage && _runnerName.IsMatch(service.Name)).Select(service => service.Name).ShouldBeEmpty(
            $"The releases leave out each service whose name matches {RunnerName}, so these images would never ship: rename them.");
    }
    //#if (!api)

    [Fact]
    public void WithoutTheApi_ComposeMigratesEachContext_BeforeEveryHost()
    {
        var services = ComposeServices.Read().ToDictionary(service => service.Name, StringComparer.Ordinal);

        RunnerProject(services, "migrate").ShouldEndWith(".Infrastructure.Persistence", Case.Sensitive, "migrate applies the business context's migrations.");
        //#if (localAuth)
        RunnerProject(services, "migrate-identity").ShouldEndWith(".Infrastructure.Auth", Case.Sensitive, "migrate-identity applies the identity context's migrations.");
        services["migrate"].DependsOn.GetValueOrDefault("migrate-identity").ShouldBe(
            "service_completed_successfully", "The business migrations run once the identity ones completed, as a release runs the bundles.");
        //#endif

        services.Values
            .Where(service => service.IsBuilt && service.Target is null && service.Project is not null && !service.Project.EndsWith(".Api", StringComparison.Ordinal))
            .Where(host => host.DependsOn.GetValueOrDefault("migrate") != "service_completed_successfully")
            .Select(host => host.Name)
            .ShouldBeEmpty("Without the API no host migrates, so each one starts once migrate completed: add migrate with condition service_completed_successfully to its depends_on.");
    }

    private static string RunnerProject(Dictionary<string, ComposeService> services, string name)
    {
        services.ShouldContainKey(name, $"Without the API no host migrates, so Compose runs {name} once, before the hosts.");
        var runner = services[name];
        runner.Target.ShouldBe(MigrateStage, $"{name} builds the Dockerfile's migrate stage, which runs the bundle of its PROJECT.");
        return runner.Project.ShouldNotBeNull($"{name} names its context's project as PROJECT.");
    }
    //#endif
}
