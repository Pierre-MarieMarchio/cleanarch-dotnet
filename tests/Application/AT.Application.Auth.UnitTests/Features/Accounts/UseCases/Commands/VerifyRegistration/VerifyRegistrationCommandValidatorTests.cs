using AppTemplate.Application.Auth.Features.Accounts.UseCases.Commands.VerifyRegistration;
using Shouldly;
using Xunit;

namespace AppTemplate.Application.Auth.UnitTests.Features.Accounts.UseCases.Commands.VerifyRegistration;

public sealed class VerifyRegistrationCommandValidatorTests
{
    private readonly VerifyRegistrationCommandValidator _validator = new();

    [Fact]
    public void AnIdentifierAndACode_AreAccepted() =>
        _validator.Validate(new VerifyRegistrationCommand("an-identifier", "12345678")).IsValid.ShouldBeTrue();

    [Theory]
    [InlineData("", "12345678", "RegistrationId")]
    [InlineData("an-identifier", "", "Code")]
    [InlineData("an-identifier", "   ", "Code")]
    public void ABlankValue_IsRejectedOnItsField(string registrationId, string code, string field) =>
        _validator.Validate(new VerifyRegistrationCommand(registrationId, code))
            .Errors.Select(error => error.PropertyName).ShouldBe([field]);

    [Fact]
    public void ValuesBeyondTheirMaximumLength_AreRejected() =>
        _validator.Validate(new VerifyRegistrationCommand(
                new string('a', VerifyRegistrationCommandValidator.MaximumRegistrationIdLength + 1),
                new string('1', VerifyRegistrationCommandValidator.MaximumCodeLength + 1)))
            .Errors.Select(error => error.PropertyName).ShouldBe(["RegistrationId", "Code"], ignoreOrder: true);
}
