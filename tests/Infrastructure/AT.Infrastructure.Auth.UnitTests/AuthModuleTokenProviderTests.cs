using AppTemplate.Infrastructure.Auth.Features.Accounts.Adapters.Providers;
using AppTemplate.Infrastructure.Auth.Features.Accounts.Rows.Models;
using AppTemplate.Infrastructure.Core.Common.Contexts;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Shouldly;
using Xunit;

namespace AppTemplate.Infrastructure.Auth.UnitTests;

public sealed class AuthModuleTokenProviderTests
{
    [Fact]
    public void AddAccountsCore_RegistersOnlyTheTokenProvidersTheModuleUses()
    {
        using var provider = BuildProvider();

        var registered = provider.GetRequiredService<IOptions<IdentityOptions>>().Value.Tokens.ProviderMap
            .ToDictionary(entry => entry.Key, entry => entry.Value.ProviderType, StringComparer.Ordinal);

        registered.ShouldBe(
            new Dictionary<string, Type>(StringComparer.Ordinal)
            {
                [TokenOptions.DefaultProvider] = typeof(DataProtectorTokenProvider<AppUser>),
                [TokenOptions.DefaultAuthenticatorProvider] = typeof(AuthenticatorTokenProvider<AppUser>),
                [PasswordResetTokenProviderName.Value] = typeof(PasswordResetTokenProvider),
                [EmailChangeTokenProviderName.Value] = typeof(EmailChangeTokenProvider),
            },
            ignoreOrder: true,
            "Identity's Email and Phone providers derive their codes from the security stamp: " +
            "a provider the module does not use is one more way to mint a code nobody checks.");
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
            .AddAccountsCore(new ConfigurationBuilder().AddInMemoryCollection(settings).Build())
            .BuildServiceProvider(validateScopes: true);
    }
}
