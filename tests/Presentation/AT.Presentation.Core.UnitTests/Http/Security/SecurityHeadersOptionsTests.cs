using AppTemplate.Presentation.Core.Http.Security;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Shouldly;
using Xunit;

namespace AppTemplate.Presentation.Core.UnitTests.Http.Security;

public sealed class SecurityHeadersOptionsTests
{
    private const string _portalPolicy = "default-src 'self'; frame-ancestors 'none'";

    private readonly SecurityHeadersOptionsValidator _validator = new();

    [Fact]
    public void TheDefaultPolicy_ForbidsEverythingAndFraming_AndIsValid()
    {
        SecurityHeadersOptions.DefaultContentSecurityPolicy
            .ShouldBe("default-src 'none'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'");

        _validator.Validate(name: null, new SecurityHeadersOptions()).Succeeded.ShouldBeTrue();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_Fails_WhenThePolicyIsBlank(string policy)
    {
        var result = _validator.Validate(name: null, new SecurityHeadersOptions { ContentSecurityPolicy = policy });

        result.Failed.ShouldBeTrue();
        result.Failures.ShouldHaveSingleItem().ShouldContain("must not be blank");
    }

    [Fact]
    public void Validate_Fails_WhenThePolicyHasAControlCharacter()
    {
        var options = new SecurityHeadersOptions { ContentSecurityPolicy = "default-src 'none'\r\nX: y; frame-ancestors 'none'" };

        _validator.Validate(name: null, options).Failures!.ShouldHaveSingleItem().ShouldContain("control character");
    }

    [Fact]
    public void Validate_Fails_WhenThePolicyForgetsFrameAncestors()
    {
        var options = new SecurityHeadersOptions { ContentSecurityPolicy = "default-src 'none'" };

        _validator.Validate(name: null, options).Failures!.ShouldHaveSingleItem().ShouldContain("frame-ancestors");
    }

    [Fact]
    public void TheFixedHeaders_AreTheThreeEveryHostSends()
    {
        SecurityHeadersValues.Fixed.ShouldBe(
            new Dictionary<string, string>
            {
                ["X-Content-Type-Options"] = "nosniff",
                ["X-Frame-Options"] = "DENY",
                ["Referrer-Policy"] = "no-referrer",
            },
            ignoreOrder: true);
    }

    [Fact]
    public void AddSecurityHeadersOptions_UsesTheDefaultTheHostGave_WhenNothingIsConfigured()
    {
        using ServiceProvider provider = Compose([], _portalPolicy);

        provider.GetRequiredService<IOptions<SecurityHeadersOptions>>().Value.ContentSecurityPolicy
            .ShouldBe(_portalPolicy);
    }

    [Fact]
    public void AddSecurityHeadersOptions_LetsTheConfigurationOverrideTheHostsDefault()
    {
        const string configured = "default-src 'none'; frame-ancestors 'self'";

        using ServiceProvider provider = Compose(
            new Dictionary<string, string?> { ["SecurityHeaders:ContentSecurityPolicy"] = configured },
            _portalPolicy);

        provider.GetRequiredService<IOptions<SecurityHeadersOptions>>().Value.ContentSecurityPolicy
            .ShouldBe(configured);
    }

    [Fact]
    public void AddSecurityHeadersOptions_RefusesAnInvalidPolicy_AtStartup()
    {
        using ServiceProvider provider = Compose(
            new Dictionary<string, string?> { ["SecurityHeaders:ContentSecurityPolicy"] = "default-src 'none'" },
            SecurityHeadersOptions.DefaultContentSecurityPolicy);

        Should.Throw<OptionsValidationException>(
            () => provider.GetRequiredService<IOptions<SecurityHeadersOptions>>().Value);
    }

    private static ServiceProvider Compose(Dictionary<string, string?> settings, string defaultPolicy)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var services = new ServiceCollection();

        services.AddSecurityHeadersOptions(configuration, defaultPolicy);

        return services.BuildServiceProvider();
    }
}
