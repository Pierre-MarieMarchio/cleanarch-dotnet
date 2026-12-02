using AppTemplate.Infrastructure.Auth.Features.Accounts.Adapters.Services;
using AppTemplate.Infrastructure.Auth.Features.Accounts.Configuration.Options;
using AppTemplate.Infrastructure.Auth.UnitTests.Fixtures;
using Microsoft.Extensions.Options;
using Shouldly;
using Xunit;

namespace AppTemplate.Infrastructure.Auth.UnitTests.Features.Accounts.Adapters.Services;

public sealed class AccountEmailFactoryPasswordResetTests
{
    private const string _resetPage = "https://localhost:5001/reset-password";

    [Fact]
    public void CreatePasswordReset_EncodesAnAddressContainingMarkup()
    {
        const string hostile = "<a href=\"https://evil.test\">click me</a>@identity.test";

        var message = CreateFactory().CreatePasswordReset(hostile, "reset-token");

        message.HtmlBody.ShouldNotContain("<a href=\"https://evil.test\"");
    }

    [Fact]
    public void CreatePasswordReset_PutsTheTokenInTheLinkFragment()
    {
        var message = CreateFactory().CreatePasswordReset("someone@identity.test", "a+token/with=reserved characters");

        message.HtmlBody.ShouldContain($"{_resetPage}#email=someone%40identity.test&amp;token=");
        message.HtmlBody.ShouldNotContain("a+token/with=reserved characters");
    }

    [Fact]
    public void CreatePasswordReset_TakesItsSubjectFromTheTemplate()
    {
        var message = CreateFactory().CreatePasswordReset("someone@identity.test", "reset-token");

        message.Subject.ShouldBe("Reset your password");
    }

    private static AccountEmailFactory CreateFactory() =>
        new(
            new OptionsWrapper<EmailConfirmationOptions>(new EmailConfirmationOptions()),
            new OptionsWrapper<PasswordResetOptions>(new PasswordResetOptions
            {
                ResetPasswordUrl = new Uri(_resetPage, UriKind.Absolute),
            }),
            new OptionsWrapper<EmailChangeOptions>(new EmailChangeOptions()),
            new FixedLanguage("en"));
}
