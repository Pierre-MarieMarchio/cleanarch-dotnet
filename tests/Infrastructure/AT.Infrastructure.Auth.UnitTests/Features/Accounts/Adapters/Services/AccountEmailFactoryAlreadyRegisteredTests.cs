using AppTemplate.Infrastructure.Auth.Features.Accounts.Adapters.Services;
using AppTemplate.Infrastructure.Auth.Features.Accounts.Configuration.Options;
using AppTemplate.Infrastructure.Auth.UnitTests.Fixtures;
using Microsoft.Extensions.Options;
using Shouldly;
using Xunit;

namespace AppTemplate.Infrastructure.Auth.UnitTests.Features.Accounts.Adapters.Services;

public sealed class AccountEmailFactoryAlreadyRegisteredTests
{
    [Fact]
    public void CreateAlreadyRegistered_TakesItsSubjectFromTheTemplate()
    {
        var message = CreateFactory().CreateAlreadyRegistered("someone@identity.test");

        message.Subject.ShouldBe("You already have an account");
    }

    [Fact]
    public void CreateAlreadyRegistered_CarriesNoLinkAndNoUnfilledPlaceholder()
    {
        var message = CreateFactory().CreateAlreadyRegistered("someone@identity.test");

        message.HtmlBody.ShouldNotContain("href", Case.Insensitive);
        message.HtmlBody.ShouldNotContain("{{");
    }

    private static AccountEmailFactory CreateFactory() =>
        new(
            new OptionsWrapper<EmailConfirmationOptions>(new EmailConfirmationOptions()),
            new OptionsWrapper<PasswordResetOptions>(new PasswordResetOptions()),
            new OptionsWrapper<EmailChangeOptions>(new EmailChangeOptions()),
            new FixedLanguage("en"));
}
