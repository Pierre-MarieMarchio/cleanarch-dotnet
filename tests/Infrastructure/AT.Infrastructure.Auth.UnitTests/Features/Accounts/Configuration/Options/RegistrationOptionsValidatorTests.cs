using System.Globalization;
using AppTemplate.Infrastructure.Auth.Features.Accounts.Configuration.Options;
using Shouldly;
using Xunit;

namespace AppTemplate.Infrastructure.Auth.UnitTests.Features.Accounts.Configuration.Options;

public sealed class RegistrationOptionsValidatorTests
{
    private static readonly RegistrationOptionsValidator _validator = new();

    [Fact]
    public void TheDefaults_AreTheDocumentedOnes_AndPass()
    {
        var defaults = new RegistrationOptions();

        defaults.CodeLifetime.ShouldBe(TimeSpan.FromMinutes(15));
        defaults.AttemptLifetime.ShouldBe(TimeSpan.FromHours(1));
        defaults.MaxFailedAttempts.ShouldBe(5);
        defaults.MaxResends.ShouldBe(3);
        defaults.MaxCodesPerHour.ShouldBe(5);
        defaults.MaxCodesPerDay.ShouldBe(20);
        _validator.Validate(name: null, defaults).Succeeded.ShouldBeTrue();
    }

    [Theory]
    [InlineData("00:00:59")]
    [InlineData("01:00:01")]
    public void Validate_RejectsACodeLifetimeOutsideTheAllowedRange(string lifetime)
    {
        var options = new RegistrationOptions { CodeLifetime = TimeSpan.Parse(lifetime, CultureInfo.InvariantCulture) };

        Refusal(options).ShouldContain("CodeLifetime");
    }

    [Theory]
    [InlineData("00:04:59")]
    [InlineData("1.00:00:01")]
    public void Validate_RejectsAnAttemptLifetimeOutsideTheAllowedRange(string lifetime)
    {
        var options = new RegistrationOptions
        {
            CodeLifetime = TimeSpan.FromMinutes(1),
            AttemptLifetime = TimeSpan.Parse(lifetime, CultureInfo.InvariantCulture),
        };

        Refusal(options).ShouldContain("AttemptLifetime");
    }

    [Fact]
    public void Validate_RejectsAnAttemptThatWouldDieBeforeItsFirstCode()
    {
        var options = new RegistrationOptions
        {
            CodeLifetime = TimeSpan.FromMinutes(30),
            AttemptLifetime = TimeSpan.FromMinutes(20),
        };

        Refusal(options).ShouldContain("must not be shorter than");
        _validator.Validate(name: null, new RegistrationOptions
        {
            CodeLifetime = TimeSpan.FromMinutes(30),
            AttemptLifetime = TimeSpan.FromMinutes(30),
        }).Succeeded.ShouldBeTrue();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(11)]
    public void Validate_RejectsAMaxFailedAttemptsOutsideTheAllowedRange(int attempts) =>
        Refusal(new RegistrationOptions { MaxFailedAttempts = attempts }).ShouldContain("MaxFailedAttempts");

    [Theory]
    [InlineData(-1)]
    [InlineData(11)]
    public void Validate_RejectsAMaxResendsOutsideTheAllowedRange(int resends) =>
        Refusal(new RegistrationOptions { MaxResends = resends }).ShouldContain("MaxResends");

    [Theory]
    [InlineData(0)]
    [InlineData(21)]
    public void Validate_RejectsAnHourlyBudgetOutsideTheAllowedRange(int codes) =>
        Refusal(new RegistrationOptions { MaxCodesPerHour = codes, MaxCodesPerDay = 100 }).ShouldContain("MaxCodesPerHour");

    [Theory]
    [InlineData(0)]
    [InlineData(101)]
    public void Validate_RejectsADailyBudgetOutsideTheAllowedRange(int codes) =>
        Refusal(new RegistrationOptions { MaxCodesPerHour = 1, MaxCodesPerDay = codes }).ShouldContain("MaxCodesPerDay");

    [Fact]
    public void Validate_RejectsADailyBudgetBelowTheHourlyOne()
    {
        Refusal(new RegistrationOptions { MaxCodesPerHour = 6, MaxCodesPerDay = 5 }).ShouldContain("must not be lower than");
        _validator.Validate(name: null, new RegistrationOptions { MaxCodesPerHour = 6, MaxCodesPerDay = 6 })
            .Succeeded.ShouldBeTrue();
    }

    private static string Refusal(RegistrationOptions options)
    {
        var result = _validator.Validate(name: null, options);

        result.Failed.ShouldBeTrue();

        return result.FailureMessage;
    }
}
