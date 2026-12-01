using AppTemplate.Application.Auth.Features.Accounts.Ports.AccountEmails;
using AppTemplate.Application.Auth.Features.Accounts.Ports.EmailTokens;
using AppTemplate.Application.Auth.Features.Accounts.UseCases.Commands.ResendConfirmationEmail;
using AppTemplate.Application.Auth.UnitTests.TestDoubles;
using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Application.Core.Common.Results;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Shouldly;
using Xunit;

namespace AppTemplate.Application.Auth.UnitTests.Features.Accounts.UseCases.Commands.ResendConfirmationEmail;

public sealed class ResendConfirmationEmailTests
{
    private readonly IEmailTokensService _emailTokens = Substitute.For<IEmailTokensService>();
    private readonly IAccountEmailFactory _emailFactory = Substitute.For<IAccountEmailFactory>();
    private readonly IBackgroundEmailSender _emails = Substitute.For<IBackgroundEmailSender>();
    private readonly ValidatedHandler<ResendConfirmationEmailCommand, Result> _useCase;

    public ResendConfirmationEmailTests() =>
        _useCase = new(
            new ResendConfirmationEmailCommandHandler(
                _emailTokens,
                _emailFactory,
                _emails,
                NullLogger<ResendConfirmationEmailCommandHandler>.Instance).Handle,
            new ResendConfirmationEmailCommandValidator());

    private static CancellationToken TestToken => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task ABlankEmail_IsRefusedBeforeAnythingIsMinted(string email)
    {
        var result = await _useCase.Handle(new ResendConfirmationEmailCommand(email), TestToken);

        result.IsFailure.ShouldBeTrue();
        result.Error!.Type.ShouldBe(ErrorType.Validation);
        result.Error.Code.ShouldBe("request.validationFailed");
        result.Error.Details!["email"].ShouldContain("Email is required.");
        _emailTokens.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task APendingAccount_IsSentAFreshLink()
    {
        GivenAnAccountIsAwaitingConfirmation();

        var result = await _useCase.Handle(ARequest(), TestToken);

        result.IsSuccess.ShouldBeTrue();

        await _emailFactory.Received(1).CreateConfirmationAsync(
            "someone@example.com",
            "confirmation-token",
            Arg.Any<CancellationToken>());

        _emails.Received(1).Enqueue(
            "someone@example.com",
            new EmailMessage("Confirm your email address", "<html>the body</html>", "the text"));
    }

    [Fact]
    public async Task AnAddressWithNothingPending_SendsNothingAndStillSucceeds()
    {
        _emailTokens.IssueEmailConfirmationAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns((string?)null);

        var result = await _useCase.Handle(ARequest(), TestToken);

        result.IsSuccess.ShouldBeTrue();
        _emailFactory.ReceivedCalls().ShouldBeEmpty();
        _emails.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task APendingAddressAndAnUnknownOne_AreAnsweredIdentically()
    {
        GivenAnAccountIsAwaitingConfirmation();
        var forPending = await _useCase.Handle(ARequest(), TestToken);

        _emailTokens.IssueEmailConfirmationAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns((string?)null);
        var forUnknown = await _useCase.Handle(
            new ResendConfirmationEmailCommand("nobody@example.com"),
            TestToken);

        forPending.IsSuccess.ShouldBeTrue();
        forUnknown.IsSuccess.ShouldBe(forPending.IsSuccess);
        forUnknown.Error.ShouldBe(forPending.Error);
    }

    [Fact]
    public async Task ACancelledRequest_Propagates()
    {
        GivenAnAccountIsAwaitingConfirmation();

        _emailFactory.CreateConfirmationAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new OperationCanceledException());

        await Should.ThrowAsync<OperationCanceledException>(() => _useCase.Handle(ARequest(), TestToken).AsTask());
    }

    private static ResendConfirmationEmailCommand ARequest() => new("someone@example.com");

    private void GivenAnAccountIsAwaitingConfirmation()
    {
        _emailTokens.IssueEmailConfirmationAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns("confirmation-token");

        _emailFactory.CreateConfirmationAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>())
            .Returns(new EmailMessage("Confirm your email address", "<html>the body</html>", "the text"));
    }
}
