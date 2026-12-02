using AppTemplate.Application.Auth.Features.Accounts.UseCases.Commands.RequestEmailChange;
using Shouldly;
using Xunit;

namespace AppTemplate.Application.Auth.UnitTests.Features.Accounts.UseCases.Commands.RequestEmailChange;

public sealed class RequestEmailChangeCommandValidatorTests
{
    private readonly RequestEmailChangeCommandValidator _validator = new();

    [Fact]
    public void AWellFormedRequest_IsAccepted() =>
        _validator.Validate(new RequestEmailChangeCommand("correct horse battery", "someone@example.com", null))
            .IsValid.ShouldBeTrue();

    [Fact]
    public void AMissingProof_IsLeftToTheReAuthenticationPolicy() =>
        _validator.Validate(new RequestEmailChangeCommand(null, "someone@example.com", null))
            .IsValid.ShouldBeTrue();

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not-an-email")]
    public void AMalformedNewEmail_IsRejected(string newEmail) =>
        _validator.Validate(new RequestEmailChangeCommand("correct horse battery", newEmail, null))
            .IsValid.ShouldBeFalse();
}
