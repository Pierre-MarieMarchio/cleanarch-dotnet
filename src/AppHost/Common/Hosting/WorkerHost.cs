using Aspire.Hosting.Dotnet;

namespace AppTemplate.AppHost.Common.Hosting;

internal sealed class WorkerHost : HostKind
{
    internal override IReadOnlyList<string> Frameworks => ["worker"];

    internal override IResourceBuilder<DotnetProjectResource>? Start(HostStart start)
    {
        var worker = start.Stack.AddHost("worker", start.Host).WithEnvironment("DOTNET_ENVIRONMENT", "Development");

        start.WaitForTheSchema(worker);

        return worker;
    }
}
