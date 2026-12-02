using AppTemplate.Application.Auth.Features.TwoFactor.UseCases.Commands.DisableTwoFactor;
using Shouldly;
using Xunit;

namespace AppTemplate.Application.Auth.UnitTests.Features.TwoFactor.UseCases.Commands.DisableTwoFactor;

public sealed class DisableTwoFactorCommandValidatorTests
{
    private readonly DisableTwoFactorCommandValidator _validator = new();

    [Fact]
    public void AWellFormedRequest_IsAccepted() =>
        _validator.Validate(new DisableTwoFactorCommand("correct horse battery", "123456")).IsValid.ShouldBeTrue();

    [Fact]
    public void AMissingProof_IsLeftToTheReAuthenticationPolicy() =>
        _validator.Validate(new DisableTwoFactorCommand(null, null)).IsValid.ShouldBeTrue();
}
