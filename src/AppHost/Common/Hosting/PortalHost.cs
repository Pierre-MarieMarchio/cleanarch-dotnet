using Aspire.Hosting.Dotnet;

namespace AppTemplate.AppHost.Common.Hosting;

internal sealed class PortalHost : HostKind
{
    internal override IReadOnlyList<string> Frameworks => ["blazor-server"];

    internal override IResourceBuilder<DotnetProjectResource>? Start(HostStart start)
    {
        var portal = start.Stack.AddHttpHost(start.Host);

        start.WaitForUpstream(portal);
        //#if (localAuth)
        start.Stack.WithSessionTokens(portal);
        //#endif
        /*#if (externalAuth)
        start.Stack.WithInteractiveClient(portal);
        #endif*/

        return portal;
    }
}
