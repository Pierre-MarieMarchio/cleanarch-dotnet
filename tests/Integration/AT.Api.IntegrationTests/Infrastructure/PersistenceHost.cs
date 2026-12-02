using AppTemplate.Infrastructure.Core.Common.Saving.Auditing;
using AppTemplate.Infrastructure.Persistence;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace AppTemplate.Api.IntegrationTests.Infrastructure;

internal static class PersistenceHost
{
    public static ServiceProvider Create(
        IReadOnlyDictionary<string, string?> settings,
        Action<ILoggingBuilder>? logging = null)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();

        var services = new ServiceCollection();

        services.AddLogging(builder => logging?.Invoke(builder));
        services.AddSingleton<IConfiguration>(configuration);
        services.AddSingleton<IAuditActor, NoActor>();
        services.AddPersistenceModule(configuration);

        return services.BuildServiceProvider();
    }

    private sealed class NoActor : IAuditActor
    {
        public Guid? UserId => null;
    }
}
