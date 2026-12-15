using AppTemplate.Application.Auth.Common.Policies;
using AppTemplate.Application.Auth.Features.Accounts.Ports.AccountEmails;
using AppTemplate.Application.Auth.Features.Accounts.Ports.Accounts;
using AppTemplate.Application.Auth.Features.Accounts.Ports.PendingRegistrations;
using AppTemplate.Application.Auth.Features.Accounts.UseCases.Commands.VerifyRegistration;
using AppTemplate.Application.Auth.Features.SecurityEvents.Ports.SecurityEventLog;
using AppTemplate.Application.Auth.Features.Sessions.Ports.SessionTokens;
using AppTemplate.Application.Auth.Features.TwoFactor.Ports.TwoFactor;
using AppTemplate.Application.Auth.UnitTests.TestDoubles;
using AppTemplate.Application.Core.Common.Events;
using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Application.Core.Common.Results;
using AppTemplate.Domain.Core.Common.Primitives;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Shouldly;
using Xunit;

namespace AppTemplate.Application.Auth.UnitTests.Features.Accounts.UseCases.Commands.VerifyRegistration;

public sealed class VerifyRegistrationTests
{
    private const string _email = "someone@example.com";
    private const string _registrationId = "0190a3b1c2d34e5f8a9b0c1d2e3f4a5b.c2VjcmV0LXNlY3JldC0xMg";
    private const string _code = "04812736";
    private const string _passwordHash = "AQAAAAIAAYagAAAAEPasswordHashOfTheRegistration";
    private const string _language = "fr";

    private static readonly DateTimeOffset _accessTokenExpiry = DateTimeOffset.UnixEpoch.AddMinutes(15);
    private static readonly DateTimeOffset _refreshTokenExpiry = DateTimeOffset.UnixEpoch.AddDays(30);
    private static readonly SessionClient _client = new("test-agent/1.0");
    private static readonly EmailMessage _notice = new("You already have an account", "<html>notice</html>", "the text");

    private readonly IPendingRegistrations _pendingRegistrations = Substitute.For<IPendingRegistrations>();
    private readonly IAccountsService _accounts = Substitute.For<IAccountsService>();
    private readonly ISessionTokensService _sessionTokens = Substitute.For<ISessionTokensService>();
    private readonly ISecurityEventLog _securityEventLog = Substitute.For<ISecurityEventLog>();
    private readonly IDomainEventPublisher _domainEvents = Substitute.For<IDomainEventPublisher>();
    private readonly IAccountEmailFactory _emailFactory = Substitute.For<IAccountEmailFactory>();
    private readonly IBackgroundEmailSender _emails = Substitute.For<IBackgroundEmailSender>();
    private readonly AccountIdentity _account = new(Guid.CreateVersion7(), _email, TwoFactorEnabled: false);
    private readonly ValidatedHandler<VerifyRegistrationCommand, Result<LoginOutcome>> _useCase;

    public VerifyRegistrationTests()
    {
        _useCase = new(
            new VerifyRegistrationCommandHandler(
                _pendingRegistrations,
                _accounts,
                new AccountEnrolmentPolicy(
                    new AccountDeletionPolicy(_securityEventLog, _domainEvents, TheClock.Start()),
                    _securityEventLog),
                new SignInCompletionPolicy(
                    _accounts,
                    Substitute.For<ITwoFactorService>(),
                    _sessionTokens,
                    _securityEventLog,
                    new StubCurrentSession(null, _client)),
                _emailFactory,
                _emails,
                NullLogger<VerifyRegistrationCommandHandler>.Instance).Handle,
            new VerifyRegistrationCommandValidator());

        _sessionTokens.StartEachSessionWith("access-token", _accessTokenExpiry, "refresh-token", _refreshTokenExpiry);
        _accounts.CanSignInAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(true);
        _emailFactory.CreateAlreadyRegistered(_email).Returns(_notice);
        _pendingRegistrations.VerifyAsync(_registrationId, _code, Arg.Any<CancellationToken>())
            .Returns(RegistrationVerificationOutcome.Accepted(_email, _passwordHash, _language));
    }

    private static CancellationToken TestToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AVerifiedCode_CreatesTheAccountFromTheRegistration_AndSignsItIn()
    {
        GivenTheCreationIs(AccountCreationOutcome.Created(_account, replacedUserId: null));

        var result = await _useCase.Handle(AValidRequest(), TestToken);

        var authenticated = result.Value.ShouldBeOfType<LoginOutcome.Authenticated>();
        authenticated.UserId.ShouldBe(_account.UserId);
        authenticated.AccessToken.ShouldBe("access-token");
        authenticated.RefreshToken.ShouldBe("refresh-token");
        await _accounts.Received(1).CreateConfirmedAsync(_email, _passwordHash, _language, Arg.Any<CancellationToken>());
        await _sessionTokens.Received(1).StartSessionAsync(_account, _client, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ANewAccount_IsRecordedAsARegistrationAndAsALogin()
    {
        GivenTheCreationIs(AccountCreationOutcome.Created(_account, replacedUserId: null));

        await _useCase.Handle(AValidRequest(), TestToken);

        await _securityEventLog.Received(1).RecordAsync(SecurityEvent.Registered(_account.UserId));
        await _securityEventLog.Received(1).RecordAsync(SecurityEvent.LoginSucceeded(_account.UserId));
        _domainEvents.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task AReplacedUnconfirmedAccount_IsRecordedAndAnnouncedAsADeletedAccount()
    {
        var replaced = Guid.CreateVersion7();
        GivenTheCreationIs(AccountCreationOutcome.Created(_account, replaced));

        var result = await _useCase.Handle(AValidRequest(), TestToken);

        result.IsSuccess.ShouldBeTrue();
        await _securityEventLog.Received(1).RecordAsync(SecurityEvent.AccountDeleted(replaced));
        await _domainEvents.Received(1).PublishAsync(
            new UserAccountDeleted(UserId.Create(replaced), TheClock.DefaultInstant),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ACodeThatDoesNotVerify_CreatesNothing()
    {
        _pendingRegistrations.VerifyAsync(_registrationId, _code, Arg.Any<CancellationToken>())
            .Returns(RegistrationVerificationOutcome.Invalid);

        var result = await _useCase.Handle(AValidRequest(), TestToken);

        result.Error!.Code.ShouldBe("auth.registration.invalid");
        result.Error.Type.ShouldBe(ErrorType.Validation);
        _accounts.ReceivedCalls().ShouldBeEmpty();
        _sessionTokens.ReceivedCalls().ShouldBeEmpty();
        _emails.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task AnAddressTakenSinceTheCodeWasMailed_IsAConflict_AndTheOwnerIsNotified()
    {
        GivenTheCreationIs(AccountCreationOutcome.AddressTaken);

        var result = await _useCase.Handle(AValidRequest(), TestToken);

        result.Error!.Code.ShouldBe("auth.registration.alreadyRegistered");
        result.Error.Type.ShouldBe(ErrorType.Conflict);
        _emails.Received(1).Enqueue(_email, _notice);
        _sessionTokens.ReceivedCalls().ShouldBeEmpty();
        _securityEventLog.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task ARejectedCreation_AnswersAsAnInvalidCode()
    {
        GivenTheCreationIs(AccountCreationOutcome.Rejected);

        var result = await _useCase.Handle(AValidRequest(), TestToken);

        result.Error!.Code.ShouldBe("auth.registration.invalid");
        _emails.ReceivedCalls().ShouldBeEmpty();
        _sessionTokens.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task AnAccountThatMayNotSignIn_GetsNoSession_AndIsToldToSignIn_NotThatTheCodeFailed()
    {
        GivenTheCreationIs(AccountCreationOutcome.Created(_account, replacedUserId: null));
        _accounts.CanSignInAsync(_account.UserId, Arg.Any<CancellationToken>()).Returns(false);

        var result = await _useCase.Handle(AValidRequest(), TestToken);

        result.IsFailure.ShouldBeTrue();
        result.Error!.Code.ShouldBe("auth.registration.signInRequired");
        result.Error.Type.ShouldBe(ErrorType.Forbidden);
        _sessionTokens.ReceivedCalls().ShouldBeEmpty();
        await _securityEventLog.Received(1).RecordAsync(
            SecurityEvent.AuthenticationFailed(_account.UserId, CredentialCheckStatus.LockedOut));
    }

    [Theory]
    [InlineData("", _code)]
    [InlineData(_registrationId, "")]
    public async Task AnIncompleteRequest_NeverReachesTheStore(string registrationId, string code)
    {
        var result = await _useCase.Handle(new VerifyRegistrationCommand(registrationId, code), TestToken);

        result.Error!.Code.ShouldBe("request.validationFailed");
        _pendingRegistrations.ReceivedCalls().ShouldBeEmpty();
    }

    private static VerifyRegistrationCommand AValidRequest() => new(_registrationId, _code);

    private void GivenTheCreationIs(AccountCreationOutcome outcome) =>
        _accounts.CreateConfirmedAsync(_email, _passwordHash, _language, Arg.Any<CancellationToken>()).Returns(outcome);
}
