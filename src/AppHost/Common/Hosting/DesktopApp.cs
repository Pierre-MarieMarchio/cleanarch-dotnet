using Aspire.Hosting.Dotnet;

namespace AppTemplate.AppHost.Common.Hosting;

internal sealed class DesktopApp : HostKind
{
    internal override IReadOnlyList<string> Frameworks => ["avalonia", "wpf"];

    internal override IResourceBuilder<DotnetProjectResource>? Start(HostStart start) => null;
}
