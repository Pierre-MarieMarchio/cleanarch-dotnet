using AppTemplate.Infrastructure.Core.Common.Contexts;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace AppTemplate.Infrastructure.Auth.UnitTests;

public sealed class AuthModuleSchemeTests
{
    [Fact]
    public async Task AddAuthModule_RegistersTheBearerScheme_AndNoIdentityCookie()
    {
        await using var provider = BuildProvider();

        var schemes = await provider.GetRequiredService<IAuthenticationSchemeProvider>().GetAllSchemesAsync();

        schemes.Select(scheme => scheme.Name).ShouldBe(
            [JwtBearerDefaults.AuthenticationScheme],
            "A bearer API reads no cookie: each Identity cookie scheme is one more way in that nothing guards.");
    }

    private static ServiceProvider BuildProvider()
    {
        var settings = new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            ["ConnectionStrings:Default"] = DatabaseProvider.DesignTimeConnectionString,
        };

        var services = new ServiceCollection();
        services.AddLogging();

        return services
            .AddAuthModule(new ConfigurationBuilder().AddInMemoryCollection(settings).Build())
            .BuildServiceProvider(validateScopes: true);
    }
}
