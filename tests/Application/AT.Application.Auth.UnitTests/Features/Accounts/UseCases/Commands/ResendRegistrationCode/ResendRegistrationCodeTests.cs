using AppTemplate.Application.Auth.Features.Accounts.Ports.AccountEmails;
using AppTemplate.Application.Auth.Features.Accounts.Ports.PendingRegistrations;
using AppTemplate.Application.Auth.Features.Accounts.UseCases.Commands.ResendRegistrationCode;
using AppTemplate.Application.Auth.Features.SecurityEvents.Ports.SecurityEventLog;
using AppTemplate.Application.Auth.UnitTests.TestDoubles;
using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Application.Core.Common.Results;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Shouldly;
using Xunit;

namespace AppTemplate.Application.Auth.UnitTests.Features.Accounts.UseCases.Commands.ResendRegistrationCode;

public sealed class ResendRegistrationCodeTests
{
    private const string _email = "someone@example.com";
    private const string _registrationId = "0190a3b1c2d34e5f8a9b0c1d2e3f4a5b.c2VjcmV0LXNlY3JldC0xMg";
    private const string _code = "73019482";
    private const string _registrationLanguage = "fr";

    private static readonly EmailMessage _codeMail = new("Your registration code", "<html>code</html>", "the text");
    private static readonly EmailMessage _notice = new("You already have an account", "<html>notice</html>", "the text");

    private readonly IPendingRegistrations _pendingRegistrations = Substitute.For<IPendingRegistrations>();
    private readonly IAccountEmailFactory _emailFactory = Substitute.For<IAccountEmailFactory>();
    private readonly IBackgroundEmailSender _emails = Substitute.For<IBackgroundEmailSender>();
    private readonly ISecurityEventLog _securityEventLog = Substitute.For<ISecurityEventLog>();
    private readonly Guid _holderId = Guid.CreateVersion7();
    private readonly ValidatedHandler<ResendRegistrationCodeCommand, Result> _useCase;

    public ResendRegistrationCodeTests()
    {
        _useCase = new(
            new ResendRegistrationCodeCommandHandler(
                _pendingRegistrations,
                _emailFactory,
                _emails,
                _securityEventLog,
                NullLogger<ResendRegistrationCodeCommandHandler>.Instance).Handle,
            new ResendRegistrationCodeCommandValidator());

        _emailFactory.CreateRegistrationCode(_code, _registrationLanguage).Returns(_codeMail);
        _emailFactory.CreateAlreadyRegistered(_email, _registrationLanguage).Returns(_notice);
    }

    public static TheoryData<RegistrationResendStatus> EveryStatus => [.. Enum.GetValues<RegistrationResendStatus>()];

    private static CancellationToken TestToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AFreshCode_IsMailedToTheAddressOfTheRegistration()
    {
        GivenTheResendIs(RegistrationResendStatus.CodeIssued);

        var result = await _useCase.Handle(new ResendRegistrationCodeCommand(_registrationId), TestToken);

        result.IsSuccess.ShouldBeTrue();
        _emails.Received(1).Enqueue(_email, _codeMail);
    }

    [Fact]
    public async Task TheResentMail_IsWrittenInTheLanguageOfTheRegistration_NotOfTheResendRequest()
    {
        GivenTheResendIs(RegistrationResendStatus.CodeIssued);

        await _useCase.Handle(new ResendRegistrationCodeCommand(_registrationId), TestToken);

        _emailFactory.Received(1).CreateRegistrationCode(_code, _registrationLanguage);
        _emailFactory.DidNotReceive().CreateRegistrationCode(Arg.Any<string>());
    }

    [Fact]
    public async Task TheResentNotice_IsWrittenInTheLanguageOfTheRegistration_NotOfTheResendRequest()
    {
        GivenTheResendIs(RegistrationResendStatus.AddressTaken);

        await _useCase.Handle(new ResendRegistrationCodeCommand(_registrationId), TestToken);

        _emailFactory.Received(1).CreateAlreadyRegistered(_email, _registrationLanguage);
        _emailFactory.DidNotReceive().CreateAlreadyRegistered(Arg.Any<string>());
    }

    [Fact]
    public async Task ARegistrationForATakenAddress_MailsANoticeAgain_AndNoCode()
    {
        GivenTheResendIs(RegistrationResendStatus.AddressTaken);

        await _useCase.Handle(new ResendRegistrationCodeCommand(_registrationId), TestToken);

        _emails.Received(1).Enqueue(_email, _notice);
        _emailFactory.DidNotReceive().CreateRegistrationCode(Arg.Any<string>(), Arg.Any<string>());
    }

    [Fact]
    public async Task AWithheldResend_MailsNothing_AndIsRecordedAsASecurityEvent_NamingTheAccountAtTheAddress()
    {
        GivenTheResendIs(RegistrationResendStatus.Withheld);

        var result = await _useCase.Handle(new ResendRegistrationCodeCommand(_registrationId), TestToken);

        result.IsSuccess.ShouldBeTrue();
        _emails.ReceivedCalls().ShouldBeEmpty();
        await _securityEventLog.Received(1).RecordAsync(SecurityEvent.RegistrationCodeWithheld(_holderId));
    }

    [Theory]
    [InlineData(RegistrationResendStatus.CodeIssued)]
    [InlineData(RegistrationResendStatus.AddressTaken)]
    [InlineData(RegistrationResendStatus.Refused)]
    public async Task AResendNotWithheldForItsBudget_RecordsNoSecurityEvent(RegistrationResendStatus status)
    {
        GivenTheResendIs(status);

        await _useCase.Handle(new ResendRegistrationCodeCommand(_registrationId), TestToken);

        _securityEventLog.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task ARefusedResend_MailsNothing()
    {
        GivenTheResendIs(RegistrationResendStatus.Refused);

        await _useCase.Handle(new ResendRegistrationCodeCommand(_registrationId), TestToken);

        _emails.ReceivedCalls().ShouldBeEmpty();
    }

    [Theory]
    [MemberData(nameof(EveryStatus))]
    public async Task EveryResend_IsAnsweredIdentically(RegistrationResendStatus status)
    {
        GivenTheResendIs(status);

        var result = await _useCase.Handle(new ResendRegistrationCodeCommand(_registrationId), TestToken);

        result.IsSuccess.ShouldBeTrue();
        result.Error.ShouldBeNull();
    }

    [Theory]
    [MemberData(nameof(EveryStatus))]
    public async Task AFailureWhileComposingTheMessage_NeverChangesTheAnswer(RegistrationResendStatus status)
    {
        GivenTheResendIs(status);
        _emailFactory.CreateRegistrationCode(Arg.Any<string>(), Arg.Any<string>())
            .Throws(new InvalidOperationException("No template."));
        _emailFactory.CreateAlreadyRegistered(Arg.Any<string>(), Arg.Any<string>())
            .Throws(new InvalidOperationException("No template."));

        var result = await _useCase.Handle(new ResendRegistrationCodeCommand(_registrationId), TestToken);

        result.IsSuccess.ShouldBeTrue();
        _emails.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task AnEmptyIdentifier_NeverReachesTheStore()
    {
        var result = await _useCase.Handle(new ResendRegistrationCodeCommand(""), TestToken);

        result.Error!.Type.ShouldBe(ErrorType.Validation);
        _pendingRegistrations.ReceivedCalls().ShouldBeEmpty();
    }

    private void GivenTheResendIs(RegistrationResendStatus status) =>
        _pendingRegistrations.ResendAsync(_registrationId, Arg.Any<CancellationToken>()).Returns(status switch
        {
            RegistrationResendStatus.CodeIssued => RegistrationResendOutcome.CodeIssued(_email, _registrationLanguage, _code),
            RegistrationResendStatus.AddressTaken => RegistrationResendOutcome.AddressTaken(_email, _registrationLanguage),
            RegistrationResendStatus.Withheld => RegistrationResendOutcome.Withheld(_holderId),
            _ => RegistrationResendOutcome.Refused,
        });
}
