using AppTemplate.Infrastructure.Auth.Features.Accounts.Adapters.Services;
using AppTemplate.Infrastructure.Auth.Features.Accounts.Configuration.Options;
using AppTemplate.Infrastructure.Auth.UnitTests.Fixtures;
using Microsoft.Extensions.Options;
using Shouldly;
using Xunit;

namespace AppTemplate.Infrastructure.Auth.UnitTests.Features.Accounts.Adapters.Services;

public sealed class AccountEmailFactoryRegistrationCodeTests
{
    private const string _code = "04812736";

    [Fact]
    public void CreateRegistrationCode_CarriesTheCode_InTheBodyAndItsTextAlternative()
    {
        var message = CreateFactory("en").CreateRegistrationCode(_code);

        message.HtmlBody.ShouldContain($"<p class=\"code\">{_code}</p>");
        message.TextBody.ShouldContain(_code);
    }

    [Fact]
    public void CreateRegistrationCode_CarriesNoLink()
    {
        var message = CreateFactory("en").CreateRegistrationCode(_code);

        message.HtmlBody.ShouldNotContain("href", Case.Insensitive);
    }

    [Theory]
    [InlineData("en", "Never share this code", "If you did not ask to create an account, ignore this email")]
    [InlineData("fr", "Ne communiquez jamais ce code", "Si vous n'êtes pas à l'origine de cette demande, ignorez ce message")]
    public void CreateRegistrationCode_WarnsNeverToShareTheCode_AndToIgnoreAnUnaskedMail(
        string language,
        string neverShare,
        string ignoreIfUnasked)
    {
        var message = CreateFactory(language).CreateRegistrationCode(_code);

        message.HtmlBody.ShouldContain(neverShare);
        message.HtmlBody.ShouldContain(ignoreIfUnasked);
    }

    [Fact]
    public void CreateRegistrationCode_TakesItsSubjectFromTheTemplate() =>
        CreateFactory("en").CreateRegistrationCode(_code).Subject.ShouldBe("Your registration code");

    [Fact]
    public void CreateRegistrationCode_InAGivenLanguage_IgnoresTheLanguageOfTheRequest()
    {
        var factory = CreateFactory("en");

        factory.CreateRegistrationCode(_code, "fr").Subject.ShouldBe("Votre code d'inscription");
        factory.CreateAlreadyRegistered("someone@identity.test", "fr").Subject.ShouldBe("Vous avez déjà un compte");
    }

    private static AccountEmailFactory CreateFactory(string language) =>
        new(
            new OptionsWrapper<PasswordResetOptions>(new PasswordResetOptions()),
            new OptionsWrapper<EmailChangeOptions>(new EmailChangeOptions()),
            new FixedLanguage(language));
}
