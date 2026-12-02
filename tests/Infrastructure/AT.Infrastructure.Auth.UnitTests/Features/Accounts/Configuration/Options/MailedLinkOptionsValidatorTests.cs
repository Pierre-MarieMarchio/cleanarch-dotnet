using AppTemplate.Infrastructure.Auth.Features.Accounts.Configuration.Options;
using AppTemplate.Infrastructure.Auth.UnitTests.Fixtures;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Shouldly;
using Xunit;

namespace AppTemplate.Infrastructure.Auth.UnitTests.Features.Accounts.Configuration.Options;

public sealed class MailedLinkOptionsValidatorTests
{
    private const string _confirmEmailKey = $"{EmailConfirmationOptions.SectionName}:ConfirmEmailUrl";

    private const string _resetPasswordKey = $"{PasswordResetOptions.SectionName}:ResetPasswordUrl";

    private const string _confirmEmailChangeKey = $"{EmailChangeOptions.SectionName}:ConfirmEmailChangeUrl";

    public static TheoryData<string> LinkKeys => [_confirmEmailKey, _resetPasswordKey, _confirmEmailChangeKey];

    [Theory]
    [MemberData(nameof(LinkKeys))]
    public void AnHttpLink_IsRefusedOutsideDevelopment(string key)
    {
        var result = Validate(key, new Uri("http://app.example.invalid/page"), TheEnvironment.Production);

        result.Failed.ShouldBeTrue();
        result.FailureMessage.ShouldContain($"'{key}'");
        result.FailureMessage.ShouldContain($"'{Environments.Production}'");
    }

    [Theory]
    [MemberData(nameof(LinkKeys))]
    public void AnHttpLink_IsAcceptedInDevelopment(string key) =>
        Validate(key, new Uri("http://localhost:5187/page"), TheEnvironment.Development).Succeeded.ShouldBeTrue();

    [Theory]
    [MemberData(nameof(LinkKeys))]
    public void AnHttpsLink_IsAcceptedOutsideDevelopment(string key) =>
        Validate(key, new Uri("https://app.example.invalid/page"), TheEnvironment.Production)
            .Succeeded.ShouldBeTrue();

    private static ValidateOptionsResult Validate(string key, Uri link, IHostEnvironment environment) => key switch
    {
        _confirmEmailKey => new EmailConfirmationOptionsValidator(environment)
            .Validate(name: null, new EmailConfirmationOptions { ConfirmEmailUrl = link }),
        _resetPasswordKey => new PasswordResetOptionsValidator(environment)
            .Validate(name: null, new PasswordResetOptions { ResetPasswordUrl = link }),
        _confirmEmailChangeKey => new EmailChangeOptionsValidator(environment)
            .Validate(name: null, new EmailChangeOptions { ConfirmEmailChangeUrl = link }),
        _ => throw new ArgumentOutOfRangeException(nameof(key), key, "No validator reads this key."),
    };
}
