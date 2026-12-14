using AppTemplate.Infrastructure.Auth.Features.Sessions.Configuration.Options;
using Shouldly;
using Xunit;

namespace AppTemplate.Infrastructure.Auth.UnitTests.Features.Sessions.Configuration.Options;

public sealed class RefreshTokenOptionsValidatorTests
{
    private static readonly RefreshTokenOptionsValidator _validator = new();

    [Fact]
    public void Validate_AcceptsTheDefaults_WhichBoundNoSession()
    {
        var defaults = new RefreshTokenOptions();

        defaults.MaximumSessionLifetimeInDays.ShouldBeNull();
        _validator.Validate(name: null, defaults).Succeeded.ShouldBeTrue();
    }

    [Theory]
    [InlineData(7, 7)]
    [InlineData(7, 30)]
    [InlineData(90, 365)]
    public void Validate_AcceptsAMaximumSessionLifetime_FromTheLifetimeTo365Days(int lifetime, int maximum)
    {
        var options = new RefreshTokenOptions { LifetimeInDays = lifetime, MaximumSessionLifetimeInDays = maximum };

        _validator.Validate(name: null, options).Succeeded.ShouldBeTrue();
    }

    [Theory]
    [InlineData(7, 6)]
    [InlineData(7, 0)]
    [InlineData(7, -1)]
    [InlineData(7, 366)]
    public void Validate_RejectsAMaximumSessionLifetime_ShorterThanTheLifetimeOrBeyond365Days(int lifetime, int maximum)
    {
        var options = new RefreshTokenOptions { LifetimeInDays = lifetime, MaximumSessionLifetimeInDays = maximum };

        var result = _validator.Validate(name: null, options);

        result.Failed.ShouldBeTrue();
        result.FailureMessage.ShouldContain("'RefreshToken:MaximumSessionLifetimeInDays'");
    }
}
