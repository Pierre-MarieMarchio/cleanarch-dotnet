using AppTemplate.Application.Auth.Features.Accounts.Ports.AccountEmails;
using AppTemplate.Application.Auth.Features.Accounts.Ports.EmailTokens;
using AppTemplate.Application.Auth.Features.Accounts.UseCases.Commands.RequestEmailChange;
using AppTemplate.Application.Auth.UnitTests.TestDoubles;
using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Application.Core.Common.Results;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Shouldly;
using Xunit;

namespace AppTemplate.Application.Auth.UnitTests.Features.Accounts.UseCases.Commands.RequestEmailChange;

public sealed class RequestEmailChangeTests
{
    private static readonly Guid _callerId = Guid.CreateVersion7();

    private readonly IEmailTokensService _emailTokens = Substitute.For<IEmailTokensService>();
    private readonly IAccountEmailFactory _emailFactory = Substitute.For<IAccountEmailFactory>();
    private readonly IEmailSender _emailSender = Substitute.For<IEmailSender>();

    private static CancellationToken TestToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AnAnonymousCaller_IsRefused()
    {
        var result = await UseCaseFor(StubCurrentUser.Anonymous)
            .Handle(ARequest(), TestToken);

        result.IsFailure.ShouldBeTrue();
        result.Error!.Code.ShouldBe("auth.required");
        _emailTokens.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task AMalformedAddress_NeverReachesTheStore()
    {
        var result = await UseCase().Handle(
            new RequestEmailChangeCommand(TheReAuthenticationPolicy.Password, "not-an-email", null), TestToken);

        result.IsFailure.ShouldBeTrue();
        result.Error!.Type.ShouldBe(ErrorType.Validation);
        _emailTokens.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task ARefusedProof_IssuesNoTokenAndSendsNothing()
    {
        var result = await UseCase().Handle(
            new RequestEmailChangeCommand("not it", "new@example.com", null), TestToken);

        result.Error!.Details!.Keys.ShouldBe(["currentPassword"]);
        _emailTokens.ReceivedCalls().ShouldBeEmpty();
        _emailSender.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task AnAccountThatNoLongerExists_IsAnsweredAsUnauthenticatedAndSendsNothing()
    {
        GivenTheOutcomeIs(EmailChangeRequestOutcome.NoSuchAccount);

        var result = await UseCase().Handle(ARequest(), TestToken);

        result.IsFailure.ShouldBeTrue();
        result.Error!.Code.ShouldBe("auth.required");
        _emailSender.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task AWrongCurrentPassword_IsRefused()
    {
        GivenTheOutcomeIs(EmailChangeRequestOutcome.IncorrectCurrentPassword);

        var result = await UseCase().Handle(ARequest(), TestToken);

        result.IsFailure.ShouldBeTrue();
        result.Error!.Code.ShouldBe("request.validationFailed");
        result.Error.Details!["currentPassword"].ShouldContain("The current password is incorrect.");
        _emailFactory.ReceivedCalls().ShouldBeEmpty();
        _emailSender.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task AnAvailableAddress_IsSentAConfirmationLink()
    {
        GivenTheOutcomeIs(EmailChangeRequestOutcome.Issued("the-token"));
        _emailFactory.CreateEmailChange("new@example.com", "the-token")
            .Returns(new EmailMessage("Confirm your new email address", "<html>the body</html>", "the text"));

        var result = await UseCase().Handle(ARequest(), TestToken);

        result.IsSuccess.ShouldBeTrue();

        await _emailSender.Received(1).SendAsync(
            "new@example.com",
            new EmailMessage("Confirm your new email address", "<html>the body</html>", "the text"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AnAlreadyTakenAddress_IsSentTheNotice_AndStillSucceeds()
    {
        GivenTheOutcomeIs(EmailChangeRequestOutcome.AddressAlreadyRegistered);
        _emailFactory.CreateAlreadyRegistered("new@example.com")
            .Returns(new EmailMessage("You already have an account", "<html>notice</html>", "the text"));

        var result = await UseCase().Handle(ARequest(), TestToken);

        result.IsSuccess.ShouldBeTrue();
        await _emailSender.Received(1).SendAsync(
            "new@example.com",
            new EmailMessage("You already have an account", "<html>notice</html>", "the text"),
            Arg.Any<CancellationToken>());
        _emailFactory.DidNotReceive().CreateEmailChange(Arg.Any<string>(), Arg.Any<string>());
    }

    [Fact]
    public async Task AFreeAddressAndATakenOne_AreAnsweredIdentically()
    {
        GivenTheOutcomeIs(EmailChangeRequestOutcome.Issued("the-token"));
        _emailFactory.CreateEmailChange(Arg.Any<string>(), Arg.Any<string>())
            .Returns(new EmailMessage("Confirm your new email address", "<html>the body</html>", "the text"));
        var forFree = await UseCase().Handle(ARequest(), TestToken);

        GivenTheOutcomeIs(EmailChangeRequestOutcome.AddressAlreadyRegistered);
        _emailFactory.CreateAlreadyRegistered(Arg.Any<string>())
            .Returns(new EmailMessage("You already have an account", "<html>notice</html>", "the text"));
        var forTaken = await UseCase().Handle(ARequest(), TestToken);

        forTaken.IsSuccess.ShouldBe(forFree.IsSuccess);
        forTaken.Error.ShouldBe(forFree.Error);
        _emailSender.ReceivedCalls().Count().ShouldBe(2);
    }

    [Fact]
    public async Task AFailedNotice_StillSucceeds()
    {
        GivenTheOutcomeIs(EmailChangeRequestOutcome.AddressAlreadyRegistered);
        _emailFactory.CreateAlreadyRegistered(Arg.Any<string>())
            .Returns(new EmailMessage("You already have an account", "<html>notice</html>", "the text"));
        _emailSender.SendAsync(Arg.Any<string>(), Arg.Any<EmailMessage>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("The relay is unreachable."));

        var result = await UseCase().Handle(ARequest(), TestToken);

        result.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task AnUnreachableRelay_StillSucceeds()
    {
        GivenTheOutcomeIs(EmailChangeRequestOutcome.Issued("the-token"));
        _emailFactory.CreateEmailChange(Arg.Any<string>(), Arg.Any<string>())
            .Returns(new EmailMessage("Confirm your new email address", "<html>the body</html>", "the text"));
        _emailSender.SendAsync(Arg.Any<string>(), Arg.Any<EmailMessage>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("The relay is unreachable."));

        var result = await UseCase().Handle(ARequest(), TestToken);

        result.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task ACancelledDelivery_Propagates()
    {
        GivenTheOutcomeIs(EmailChangeRequestOutcome.Issued("the-token"));
        _emailFactory.CreateEmailChange(Arg.Any<string>(), Arg.Any<string>())
            .Returns(new EmailMessage("Confirm your new email address", "<html>the body</html>", "the text"));
        _emailSender.SendAsync(Arg.Any<string>(), Arg.Any<EmailMessage>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new OperationCanceledException());

        await Should.ThrowAsync<OperationCanceledException>(() => UseCase().Handle(ARequest(), TestToken).AsTask());
    }

    private static RequestEmailChangeCommand ARequest() =>
        new(TheReAuthenticationPolicy.Password, "new@example.com", null);

    private void GivenTheOutcomeIs(EmailChangeRequestOutcome request) =>
        _emailTokens.IssueEmailChangeAsync(_callerId, Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(request);

    private ValidatedHandler<RequestEmailChangeCommand, Result> UseCaseFor(ICurrentUser currentUser) =>
        new(new RequestEmailChangeCommandHandler(_emailTokens,
            TheReAuthenticationPolicy.OverAPasswordAccount(_callerId),
            _emailFactory,
            _emailSender,
            currentUser,
            NullLogger<RequestEmailChangeCommandHandler>.Instance).Handle, new RequestEmailChangeCommandValidator());

    private ValidatedHandler<RequestEmailChangeCommand, Result> UseCase() => UseCaseFor(StubCurrentUser.WithId(_callerId));
}
