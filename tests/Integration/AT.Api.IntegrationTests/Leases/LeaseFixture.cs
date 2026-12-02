using AppTemplate.Application.Core.Common.Ports;
//#if (files)
using AppTemplate.Application.Features.Files.Ports.OwnerQuotaLock;
//#endif
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace AppTemplate.Api.IntegrationTests.Infrastructure;

public sealed class LeaseFixture : IAsyncLifetime
{
    private readonly DatabaseServer _server = new("apptemplate_lease_tests");

    private readonly List<ServiceProvider> _hosts = [];

    public CapturedLogs Logs { get; } = new();

    public async ValueTask InitializeAsync() =>
        await _server.StartAsync(TestContext.Current.CancellationToken);

    public ILeaderLease CreateLease() => CreateHost().GetRequiredService<ILeaderLease>();

    //#if (files)
    public IOwnerQuotaLock CreateQuotaLock() => CreateHost().GetRequiredService<IOwnerQuotaLock>();

    //#endif
    private ServiceProvider CreateHost()
    {
        var host = PersistenceHost.Create(
            new Dictionary<string, string?>(StringComparer.Ordinal)
            {
                ["ConnectionStrings:Default"] = _server.ConnectionString,
            },
            logging => logging.AddProvider(new CapturingLoggerProvider(Logs)));
        _hosts.Add(host);

        return host;
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var host in _hosts)
        {
            await host.DisposeAsync();
        }

        await _server.DisposeAsync();
    }
}
