using AppTemplate.Infrastructure.Core.Common.Contexts;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Shouldly;
using Xunit;

namespace AppTemplate.Infrastructure.Auth.UnitTests;

public sealed class AuthModuleSignInTests
{
    [Fact]
    public void AddAccountsCore_RequiresAConfirmedEmailToSignIn_SoAnUnconfirmedAccountHoldsNoSession()
    {
        using var provider = BuildProvider();

        provider.GetRequiredService<IOptions<IdentityOptions>>().Value.SignIn.RequireConfirmedEmail.ShouldBeTrue(
            "an unconfirmed account left from before the mailed code cannot sign in, so it holds no " +
            "session for the verified registration that replaces it to end.");
    }

    [Fact]
    public void AddAccountsCore_RefusesToTurnOffTheConfirmedEmailRequirement()
    {
        using var provider = BuildProvider(("Identity:RequireConfirmedEmail", "false"));

        var refusal = Should.Throw<OptionsValidationException>(
            () => provider.GetRequiredService<IOptions<IdentityOptions>>().Value);

        refusal.Message.ShouldContain("'Identity:RequireConfirmedEmail' cannot be disabled");
    }

    private static ServiceProvider BuildProvider(params (string Key, string Value)[] settings)
    {
        var values = new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            ["ConnectionStrings:Default"] = DatabaseProvider.DesignTimeConnectionString,
        };
        foreach (var (key, value) in settings)
        {
            values[key] = value;
        }

        var services = new ServiceCollection();
        services.AddLogging();

        return services
            .AddAccountsCore(new ConfigurationBuilder().AddInMemoryCollection(values).Build())
            .BuildServiceProvider(validateScopes: true);
    }
}
