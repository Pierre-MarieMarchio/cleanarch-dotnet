using Aspire.Hosting.Dotnet;

namespace AppTemplate.AppHost.Common.Hosting;

internal sealed class McpServerHost : HostKind
{
    internal override IReadOnlyList<string> Frameworks => ["mcp"];

    internal override IResourceBuilder<DotnetProjectResource>? Start(HostStart start)
    {
        var server = start.Stack.AddHttpHost(start.Host);

        start.WaitForUpstream(server);
        /*#if (externalAuth)
        server.WithEnvironment("Mcp__Resource", $"{server.GetEndpoint("http")}/mcp");
        #endif*/

        return server;
    }
}
