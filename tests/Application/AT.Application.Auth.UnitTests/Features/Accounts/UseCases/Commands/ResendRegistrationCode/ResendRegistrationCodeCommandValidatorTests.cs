using AppTemplate.Application.Auth.Features.Accounts.UseCases.Commands.ResendRegistrationCode;
using Shouldly;
using Xunit;

namespace AppTemplate.Application.Auth.UnitTests.Features.Accounts.UseCases.Commands.ResendRegistrationCode;

public sealed class ResendRegistrationCodeCommandValidatorTests
{
    private readonly ResendRegistrationCodeCommandValidator _validator = new();

    [Fact]
    public void AnIdentifier_IsAccepted() =>
        _validator.Validate(new ResendRegistrationCodeCommand("an-identifier")).IsValid.ShouldBeTrue();

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void ABlankIdentifier_IsRejected(string registrationId) =>
        _validator.Validate(new ResendRegistrationCodeCommand(registrationId)).IsValid.ShouldBeFalse();

    [Fact]
    public void AnIdentifierBeyondTheMaximumLength_IsRejected() =>
        _validator.Validate(new ResendRegistrationCodeCommand(
                new string('a', ResendRegistrationCodeCommandValidator.MaximumRegistrationIdLength + 1)))
            .IsValid.ShouldBeFalse();
}
