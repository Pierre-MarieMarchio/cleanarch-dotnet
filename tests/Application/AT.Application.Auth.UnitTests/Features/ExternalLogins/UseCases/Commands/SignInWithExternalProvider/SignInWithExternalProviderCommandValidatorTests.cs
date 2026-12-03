using AppTemplate.Application.Auth.Features.ExternalLogins.UseCases.Commands.SignInWithExternalProvider;
using Shouldly;
using Xunit;

namespace AppTemplate.Application.Auth.UnitTests.Features.ExternalLogins.UseCases.Commands.SignInWithExternalProvider;

public sealed class SignInWithExternalProviderCommandValidatorTests
{
    private readonly SignInWithExternalProviderCommandValidator _validator = new();

    private static CancellationToken TestToken => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("", "an-id-token", "a-nonce")]
    [InlineData("   ", "an-id-token", "a-nonce")]
    [InlineData("google", "", "a-nonce")]
    [InlineData("google", "   ", "a-nonce")]
    [InlineData("google", "an-id-token", "")]
    [InlineData("google", "an-id-token", "   ")]
    public async Task AMissingField_IsRejected(string provider, string idToken, string nonce)
    {
        var result = await _validator.ValidateAsync(
            new SignInWithExternalProviderCommand(provider, idToken, nonce),
            TestToken);

        result.IsValid.ShouldBeFalse();
    }

    [Fact]
    public async Task ARequestWithoutANonce_IsLeftForTheProvidersSetting()
    {
        var result = await _validator.ValidateAsync(
            new SignInWithExternalProviderCommand("google", "an-id-token", Nonce: null),
            TestToken);

        result.IsValid.ShouldBeTrue("only the provider's RequireNonce decides whether a sign-in may omit it.");
    }

    [Theory]
    [InlineData("google", "not-a-jwt")]
    [InlineData("a-provider-nobody-configured", "a.b.c")]
    public async Task AWellFormedRequest_IsLeftForTheVerifierToRefuse(string provider, string idToken)
    {
        var result = await _validator.ValidateAsync(
            new SignInWithExternalProviderCommand(provider, idToken, "a-nonce"),
            TestToken);

        result.IsValid.ShouldBeTrue();
    }
}
