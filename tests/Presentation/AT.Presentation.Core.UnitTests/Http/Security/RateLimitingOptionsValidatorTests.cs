using System.Globalization;
using AppTemplate.Presentation.Core.Http.Security;
using Shouldly;
using Xunit;

namespace AppTemplate.Presentation.Core.UnitTests.Http.Security;

public sealed class RateLimitingOptionsValidatorTests
{
    private readonly RateLimitingOptionsValidator _validator = new();

    [Fact]
    public void Validate_Succeeds_ForTheDefaults() => _validator.Validate(name: null, new RateLimitingOptions()).Succeeded.ShouldBeTrue();

    [Theory]
    [InlineData("00:00:01")]
    [InlineData("1.00:00:00")]
    public void Validate_Succeeds_AtEachWindowBoundary(string window)
    {
        var options = new RateLimitingOptions { Window = TimeSpan.Parse(window, CultureInfo.InvariantCulture) };

        _validator.Validate(name: null, options).Succeeded.ShouldBeTrue();
    }

    [Theory]
    [InlineData("00:00:00")]
    [InlineData("00:00:00.500")]
    [InlineData("1.00:00:01")]
    public void Validate_Fails_WhenTheWindowIsOutOfRange(string window)
    {
        var options = new RateLimitingOptions { Window = TimeSpan.Parse(window, CultureInfo.InvariantCulture) };

        var result = _validator.Validate(name: null, options);

        result.Failed.ShouldBeTrue();
        result.FailureMessage.ShouldContain("RateLimiting:Window");
    }

    [Theory]
    [InlineData(0)]
    public void Validate_Fails_WhenAPermitLimitIsBelowOne(int permits)
    {
        /*#if (api && localAuth)*/
        var options = new RateLimitingOptions { AuthenticationPermitLimit = permits, GlobalPermitLimit = permits, ReadinessPermitLimit = permits };
        /*#else
        var options = new RateLimitingOptions { GlobalPermitLimit = permits, ReadinessPermitLimit = permits };
        #endif*/

        var result = _validator.Validate(name: null, options);

        result.Failed.ShouldBeTrue();
        //#if (api && localAuth)
        result.FailureMessage.ShouldContain("RateLimiting:AuthenticationPermitLimit");
        //#endif
        result.FailureMessage.ShouldContain("RateLimiting:GlobalPermitLimit");
        result.FailureMessage.ShouldContain("RateLimiting:ReadinessPermitLimit");
    }
}
