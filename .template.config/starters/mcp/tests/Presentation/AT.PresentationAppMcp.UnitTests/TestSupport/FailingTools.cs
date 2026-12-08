using AppTemplate.Application.Core.Common.Concurrency;
using AppTemplate.PresentationAppMcp.Common.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Server;

namespace AppTemplate.PresentationAppMcp.UnitTests.TestSupport;

[McpServerToolType]
internal sealed class FailingTools
{
    internal const string Fails = "probe_fail";

    internal const string Conflicts = "probe_conflict";

    internal const string Secret = "connection string of the reporting replica";

    private FailingTools()
    {
    }

    internal static void Offer(IServiceCollection services) => services.AddMcpServer().WithTools<FailingTools>();

    [McpServerTool(Name = Fails, ReadOnly = true)]
    [Authorize(Policy = ToolPolicies.Read)]
    public static string Fail() => throw new InvalidOperationException(Secret);

    [McpServerTool(Name = Conflicts, Destructive = false)]
    [Authorize(Policy = ToolPolicies.Write)]
    public static string Conflict() => throw new ConcurrencyConflictException(Secret);
}
