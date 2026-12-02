using AppTemplate.Infrastructure.Auth.Features.Accounts.Adapters.Services;
using AppTemplate.Infrastructure.Auth.Features.Accounts.Configuration.Options;
using AppTemplate.Infrastructure.Auth.UnitTests.Fixtures;
using Microsoft.Extensions.Options;
using Shouldly;
using Xunit;

namespace AppTemplate.Infrastructure.Auth.UnitTests.Features.Accounts.Adapters.Services;

public sealed class AccountEmailFactoryAddressChangedTests
{
    private static readonly DateTimeOffset _changedAt = new(2026, 8, 3, 14, 5, 0, TimeSpan.FromHours(2));

    [Fact]
    public void CreateAddressChanged_TakesItsSubjectFromTheTemplate()
    {
        var message = CreateFactory().CreateAddressChanged(_changedAt);

        message.Subject.ShouldBe("The email address of your account was changed");
    }

    [Fact]
    public void CreateAddressChanged_SaysWhenInUtc_AndLeavesNoPlaceholderUnfilled()
    {
        var message = CreateFactory().CreateAddressChanged(_changedAt);

        message.HtmlBody.ShouldContain("2026-08-03 12:05 UTC");
        message.TextBody.ShouldContain("2026-08-03 12:05 UTC");
        message.HtmlBody.ShouldNotContain("{{");
    }

    private static AccountEmailFactory CreateFactory() =>
        new(
            new OptionsWrapper<EmailConfirmationOptions>(new EmailConfirmationOptions()),
            new OptionsWrapper<PasswordResetOptions>(new PasswordResetOptions()),
            new OptionsWrapper<EmailChangeOptions>(new EmailChangeOptions()),
            new FixedLanguage("en"));
}
