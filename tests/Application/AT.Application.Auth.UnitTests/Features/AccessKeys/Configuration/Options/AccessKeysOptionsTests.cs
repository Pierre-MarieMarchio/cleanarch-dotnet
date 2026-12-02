using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Shouldly;
using Xunit;

namespace AppTemplate.Application.Auth.UnitTests.Features.AccessKeys.Configuration.Options;

public sealed class AccessKeysOptionsTests
{
    [Theory]
    [InlineData("1")]
    [InlineData("365")]
    public void ALifetimeWithinTheBounds_LetsTheHostStart(string days)
    {
        using var provider = ComposedWith(days);

        provider.GetRequiredService<IStartupValidator>().Validate();
    }

    [Theory]
    [InlineData("0")]
    [InlineData("366")]
    public void ALifetimeOutsideTheBounds_StopsTheHostNamingTheKey(string days)
    {
        using var provider = ComposedWith(days);

        Should.Throw<OptionsValidationException>(() => provider.GetRequiredService<IStartupValidator>().Validate())
            .Message.ShouldContain("AccessKeys:MaximumLifetimeInDays");
    }

    private static ServiceProvider ComposedWith(string days)
    {
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["AccessKeys:MaximumLifetimeInDays"] = days })
            .Build());
        services.AddAuthApplication();

        return services.BuildServiceProvider();
    }
}
