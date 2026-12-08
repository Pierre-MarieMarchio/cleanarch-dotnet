using AppTemplate.Application.Auth.Features.Accounts.Ports.AccountEmails;
using AppTemplate.Application.Auth.Features.Accounts.Ports.EmailTokens;
using AppTemplate.Application.Auth.Features.Accounts.UseCases.Commands.ConfirmEmailChange;
using AppTemplate.Application.Auth.Features.SecurityEvents.Ports.SecurityEventLog;
using AppTemplate.Application.Auth.Features.Sessions.Ports.SessionTokens;
using AppTemplate.Application.Auth.UnitTests.TestDoubles;
using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Application.Core.Common.Results;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Shouldly;
using Xunit;

namespace AppTemplate.Application.Auth.UnitTests.Features.Accounts.UseCases.Commands.ConfirmEmailChange;

public sealed class ConfirmEmailChangeTests
{
    private const string _previousEmail = "old@example.com";

    private static readonly Guid _callerId = Guid.CreateVersion7();
    private static readonly EmailMessage _notice = new("Your address changed", "<p>notice</p>", "notice");

    private readonly IEmailTokensService _emailTokens = Substitute.For<IEmailTokensService>();
    private readonly ISessionTokensService _sessionTokens = Substitute.For<ISessionTokensService>();
    private readonly ISecurityEventLog _securityEventLog = Substitute.For<ISecurityEventLog>();
    private readonly IAccountEmailFactory _emailFactory = Substitute.For<IAccountEmailFactory>();
    private readonly IEmailSender _emailSender = Substitute.For<IEmailSender>();

    public ConfirmEmailChangeTests() =>
        _emailFactory.CreateAddressChanged(TheClock.DefaultInstant).Returns(_notice);

    private static CancellationToken TestToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AnAnonymousCaller_IsRefused()
    {
        var result = await UseCaseFor(StubCurrentUser.Anonymous)
            .Handle(new ConfirmEmailChangeCommand("new@example.com", "a-token"), TestToken);

        result.IsFailure.ShouldBeTrue();
        result.Error!.Code.ShouldBe("auth.required");
        _emailTokens.ReceivedCalls().ShouldBeEmpty();
    }

    [Theory]
    [InlineData("", "a-token")]
    [InlineData("new@example.com", "")]
    public async Task AMalformedRequest_NeverRedeemsAnything(string newEmail, string token)
    {
        var result = await UseCase().Handle(new ConfirmEmailChangeCommand(newEmail, token), TestToken);

        result.IsFailure.ShouldBeTrue();
        result.Error!.Type.ShouldBe(ErrorType.Validation);
        _emailTokens.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task ASuccessfulChange_Succeeds()
    {
        GivenTheOutcomeIs(EmailChangeOutcome.Changed(_previousEmail));

        var result = await UseCase().Handle(ARequest(), TestToken);

        result.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task ABadToken_AnswersWithTheInvalidLinkError()
    {
        GivenTheOutcomeIs(EmailChangeOutcome.InvalidToken);

        var result = await UseCase().Handle(ARequest(), TestToken);

        result.IsFailure.ShouldBeTrue();
        result.Error.ShouldBe(Error.Validation(
            "auth.changeEmail.invalid",
            "The email change link is invalid or has expired."));
    }

    [Fact]
    public async Task ARejectedNewAddress_ReportsTheStoresMessage()
    {
        GivenTheOutcomeIs(EmailChangeOutcome.Rejected("That address is not allowed."));

        var result = await UseCase().Handle(ARequest(), TestToken);

        result.IsFailure.ShouldBeTrue();
        result.Error!.Details!["email"].ShouldContain("That address is not allowed.");
    }

    [Fact]
    public async Task ASuccessfulChange_RevokesEveryRefreshTokenForTheAccount()
    {
        GivenTheOutcomeIs(EmailChangeOutcome.Changed(_previousEmail));

        await UseCase().Handle(ARequest(), TestToken);

        await _sessionTokens.Received(1).RevokeAllRefreshTokensAsync(_callerId, cancellationToken: Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ASuccessfulChange_RecordsTheSecurityStampRotation()
    {
        GivenTheOutcomeIs(EmailChangeOutcome.Changed(_previousEmail));

        await UseCase().Handle(ARequest(), TestToken);

        await _securityEventLog.Received(1).RecordAsync(SecurityEvent.SecurityStampRotated(_callerId));
    }

    [Fact]
    public async Task ASuccessfulChange_TellsThePreviousAddressOnce()
    {
        GivenTheOutcomeIs(EmailChangeOutcome.Changed(_previousEmail));

        await UseCase().Handle(ARequest(), TestToken);

        await _emailSender.Received(1).SendAsync(Arg.Any<string>(), Arg.Any<EmailMessage>(), Arg.Any<CancellationToken>());
        await _emailSender.Received(1).SendAsync(_previousEmail, _notice, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AnUnreachableRelay_StillCompletesTheChange()
    {
        GivenTheOutcomeIs(EmailChangeOutcome.Changed(_previousEmail));
        _emailSender.SendAsync(Arg.Any<string>(), Arg.Any<EmailMessage>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("The relay is unreachable."));

        var result = await UseCase().Handle(ARequest(), TestToken);

        result.IsSuccess.ShouldBeTrue();
        await _sessionTokens.Received(1).RevokeAllRefreshTokensAsync(_callerId, cancellationToken: Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ACancelledNotice_Propagates()
    {
        GivenTheOutcomeIs(EmailChangeOutcome.Changed(_previousEmail));
        _emailSender.SendAsync(Arg.Any<string>(), Arg.Any<EmailMessage>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new OperationCanceledException());

        await Should.ThrowAsync<OperationCanceledException>(() => UseCase().Handle(ARequest(), TestToken).AsTask());
    }

    [Fact]
    public async Task AFailedChange_RevokesNothing()
    {
        GivenTheOutcomeIs(EmailChangeOutcome.InvalidToken);

        await UseCase().Handle(ARequest(), TestToken);

        await _sessionTokens.DidNotReceiveWithAnyArgs().RevokeAllRefreshTokensAsync(Guid.Empty, cancellationToken: Arg.Any<CancellationToken>());
        _securityEventLog.ReceivedCalls().ShouldBeEmpty();
        _emailSender.ReceivedCalls().ShouldBeEmpty();
    }

    private static ConfirmEmailChangeCommand ARequest() => new("new@example.com", "a-token");

    private void GivenTheOutcomeIs(EmailChangeOutcome confirmation) =>
        _emailTokens.ChangeEmailAsync(_callerId, Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(confirmation);

    private ValidatedHandler<ConfirmEmailChangeCommand, Result> UseCaseFor(ICurrentUser currentUser) =>
        new(
            new ConfirmEmailChangeCommandHandler(
                _emailTokens,
                TheCredentialInvalidationPolicy.Over(_sessionTokens, _securityEventLog),
                _emailFactory,
                _emailSender,
                TheClock.Start(),
                currentUser,
                NullLogger<ConfirmEmailChangeCommandHandler>.Instance).Handle,
            new ConfirmEmailChangeCommandValidator());

    private ValidatedHandler<ConfirmEmailChangeCommand, Result> UseCase() => UseCaseFor(StubCurrentUser.WithId(_callerId));
}
