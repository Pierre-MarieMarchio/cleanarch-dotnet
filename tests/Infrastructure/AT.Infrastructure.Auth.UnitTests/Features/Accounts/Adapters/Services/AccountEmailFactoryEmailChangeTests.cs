using AppTemplate.Infrastructure.Auth.Features.Accounts.Adapters.Services;
using AppTemplate.Infrastructure.Auth.Features.Accounts.Configuration.Options;
using AppTemplate.Infrastructure.Auth.UnitTests.Fixtures;
using Microsoft.Extensions.Options;
using Shouldly;
using Xunit;

namespace AppTemplate.Infrastructure.Auth.UnitTests.Features.Accounts.Adapters.Services;

public sealed class AccountEmailFactoryEmailChangeTests
{
    private const string _confirmPage = "https://localhost:5001/confirm-email-change";

    [Fact]
    public void CreateEmailChange_EncodesAnAddressContainingMarkup()
    {
        const string hostile = "<a href=\"https://evil.test\">click me</a>@identity.test";

        var message = CreateFactory().CreateEmailChange(hostile, "change-token");

        message.HtmlBody.ShouldNotContain("<a href=\"https://evil.test\"");
    }

    [Fact]
    public void CreateEmailChange_PutsTheTokenInTheLinkFragment()
    {
        var message = CreateFactory().CreateEmailChange("someone.new@identity.test", "a+token/with=reserved characters");

        message.HtmlBody.ShouldContain($"{_confirmPage}#email=someone.new%40identity.test&amp;token=");
        message.HtmlBody.ShouldNotContain("a+token/with=reserved characters");
    }

    [Fact]
    public void CreateEmailChange_TakesItsSubjectFromTheTemplate()
    {
        var message = CreateFactory().CreateEmailChange("someone.new@identity.test", "change-token");

        message.Subject.ShouldBe("Confirm your new email address");
    }

    private static AccountEmailFactory CreateFactory() =>
        new(
            new OptionsWrapper<EmailConfirmationOptions>(new EmailConfirmationOptions()),
            new OptionsWrapper<PasswordResetOptions>(new PasswordResetOptions()),
            new OptionsWrapper<EmailChangeOptions>(new EmailChangeOptions
            {
                ConfirmEmailChangeUrl = new Uri(_confirmPage, UriKind.Absolute),
            }),
            new FixedLanguage("en"));
}
