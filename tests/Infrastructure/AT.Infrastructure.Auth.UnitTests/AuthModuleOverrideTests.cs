using AppTemplate.Infrastructure.Auth.Common.Identity;
using AppTemplate.Infrastructure.Core.Common.Contexts;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Shouldly;
using Xunit;

namespace AppTemplate.Infrastructure.Auth.UnitTests;

public sealed class AuthModuleOverrideTests
{
    private static readonly IConfiguration _configuration = new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            ["ConnectionStrings:Default"] = DatabaseProvider.DesignTimeConnectionString,
        })
        .Build();

    [Fact]
    public async Task AUserDirectoryRegisteredBeforeTheModule_IsTheOneResolved()
    {
        var own = Substitute.For<IAppUserDirectory>();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddScoped(_ => own);

        services.AddAccountsCore(_configuration);

        await using var provider = services.BuildServiceProvider(validateScopes: true);
        await using var scope = provider.CreateAsyncScope();

        scope.ServiceProvider.GetRequiredService<IAppUserDirectory>().ShouldBeSameAs(
            own,
            "A team replaces an adapter by registering its own before the module's call: the module adds its "
            + "user directory only where none is registered yet.");
    }
}
