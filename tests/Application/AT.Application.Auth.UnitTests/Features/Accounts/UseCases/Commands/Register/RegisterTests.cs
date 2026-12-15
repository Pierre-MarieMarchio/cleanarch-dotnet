using AppTemplate.Application.Auth.Features.Accounts.Ports.AccountEmails;
using AppTemplate.Application.Auth.Features.Accounts.Ports.PendingRegistrations;
using AppTemplate.Application.Auth.Features.Accounts.UseCases.Commands.Register;
using AppTemplate.Application.Auth.Features.SecurityEvents.Ports.SecurityEventLog;
using AppTemplate.Application.Auth.UnitTests.TestDoubles;
using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Application.Core.Common.Results;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Shouldly;
using Xunit;

namespace AppTemplate.Application.Auth.UnitTests.Features.Accounts.UseCases.Commands.Register;

public sealed class RegisterTests
{
    private const string _email = "someone@example.com";
    private const string _password = "correct horse battery";
    private const string _registrationId = "0190a3b1c2d34e5f8a9b0c1d2e3f4a5b.c2VjcmV0LXNlY3JldC0xMg";
    private const string _code = "04812736";

    private static readonly EmailMessage _codeMail = new("Your registration code", "<html>code</html>", "the text");
    private static readonly EmailMessage _notice = new("You already have an account", "<html>notice</html>", "the text");

    private readonly IPendingRegistrations _pendingRegistrations = Substitute.For<IPendingRegistrations>();
    private readonly IAccountEmailFactory _emailFactory = Substitute.For<IAccountEmailFactory>();
    private readonly IBackgroundEmailSender _emails = Substitute.For<IBackgroundEmailSender>();
    private readonly ISecurityEventLog _securityEventLog = Substitute.For<ISecurityEventLog>();
    private readonly Guid _holderId = Guid.CreateVersion7();
    private readonly ValidatedHandler<RegisterCommand, Result<string>> _useCase;

    public RegisterTests()
    {
        _useCase = new(
            new RegisterCommandHandler(
                _pendingRegistrations,
                _emailFactory,
                _emails,
                _securityEventLog,
                NullLogger<RegisterCommandHandler>.Instance).Handle,
            new RegisterCommandValidator());

        _emailFactory.CreateRegistrationCode(_code).Returns(_codeMail);
        _emailFactory.CreateAlreadyRegistered(_email).Returns(_notice);
    }

    public static TheoryData<RegistrationStartStatus> EveryAcceptedStatus =>
    [
        RegistrationStartStatus.CodeIssued,
        RegistrationStartStatus.AddressTaken,
        RegistrationStartStatus.Withheld,
    ];

    private static CancellationToken TestToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AFreeAddress_MailsTheCode_AndAnswersTheRegistrationId()
    {
        GivenTheRegistrationIs(RegistrationStartStatus.CodeIssued);

        var result = await _useCase.Handle(AValidRequest(), TestToken);

        result.Value.ShouldBe(_registrationId);
        _emails.Received(1).Enqueue(_email, _codeMail);
        _emailFactory.DidNotReceive().CreateAlreadyRegistered(Arg.Any<string>());
    }

    [Fact]
    public async Task ATakenAddress_MailsANotice_AndNoCode()
    {
        GivenTheRegistrationIs(RegistrationStartStatus.AddressTaken);

        var result = await _useCase.Handle(AValidRequest(), TestToken);

        result.Value.ShouldBe(_registrationId);
        _emails.Received(1).Enqueue(_email, _notice);
        _emailFactory.DidNotReceive().CreateRegistrationCode(Arg.Any<string>());
    }

    [Fact]
    public async Task AWithheldRegistration_MailsNothing()
    {
        GivenTheRegistrationIs(RegistrationStartStatus.Withheld);

        var result = await _useCase.Handle(AValidRequest(), TestToken);

        result.Value.ShouldBe(_registrationId);
        _emails.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task AWithheldRegistration_IsRecordedAsASecurityEvent_NamingTheAccountAtTheAddress()
    {
        GivenTheRegistrationIs(RegistrationStartStatus.Withheld);

        await _useCase.Handle(AValidRequest(), TestToken);

        await _securityEventLog.Received(1).RecordAsync(SecurityEvent.RegistrationCodeWithheld(_holderId));
    }

    [Theory]
    [InlineData(RegistrationStartStatus.CodeIssued)]
    [InlineData(RegistrationStartStatus.AddressTaken)]
    public async Task ARegistrationWithinTheBudget_RecordsNoSecurityEvent(RegistrationStartStatus status)
    {
        GivenTheRegistrationIs(status);

        await _useCase.Handle(AValidRequest(), TestToken);

        _securityEventLog.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task EveryAcceptedRegistration_IsAnsweredIdentically()
    {
        var answers = new List<Result<string>>();

        foreach (var status in EveryAcceptedStatus)
        {
            GivenTheRegistrationIs(status);
            answers.Add(await _useCase.Handle(AValidRequest(), TestToken));
        }

        answers.ShouldAllBe(answer => answer.IsSuccess && answer.Value == _registrationId);
    }

    [Theory]
    [MemberData(nameof(EveryAcceptedStatus))]
    public async Task AFailureWhileComposingTheMessage_NeverChangesTheAnswer(RegistrationStartStatus status)
    {
        GivenTheRegistrationIs(status);
        _emailFactory.CreateRegistrationCode(Arg.Any<string>())
            .Throws(new InvalidOperationException("The template is missing."));
        _emailFactory.CreateAlreadyRegistered(Arg.Any<string>())
            .Throws(new InvalidOperationException("The template is missing."));

        var result = await _useCase.Handle(AValidRequest(), TestToken);

        result.Value.ShouldBe(_registrationId);
        _emails.ReceivedCalls().ShouldBeEmpty();
    }

    [Theory]
    [InlineData("", _password)]
    [InlineData("not-an-email", _password)]
    [InlineData(_email, "")]
    [InlineData(_email, "   ")]
    public async Task AnInvalidRequest_NeverReachesTheStore(string email, string password)
    {
        var result = await _useCase.Handle(new RegisterCommand(email, password), TestToken);

        result.Error!.Type.ShouldBe(ErrorType.Validation);
        result.Error.Code.ShouldBe("request.validationFailed");
        _pendingRegistrations.ReceivedCalls().ShouldBeEmpty();
        _emails.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task APasswordBeyondTheMaximumLength_NeverReachesTheStore()
    {
        var result = await _useCase.Handle(
            new RegisterCommand(_email, new string('a', RegisterCommandValidator.MaximumPasswordLength + 1)),
            TestToken);

        result.Error!.Type.ShouldBe(ErrorType.Validation);
        _pendingRegistrations.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task EveryFailureMessage_ReachesTheCaller()
    {
        var result = await _useCase.Handle(new RegisterCommand("", ""), TestToken);

        result.Error!.Details!.Keys.ShouldBe(["email", "password"], ignoreOrder: true);
    }

    [Fact]
    public async Task AStoreRefusal_CarriesEachExplanationOnItsFieldAndSendsNothing()
    {
        _pendingRegistrations.StartAsync(_email, _password, Arg.Any<CancellationToken>())
            .Returns(RegistrationStartOutcome.Rejected("Email 'x' is invalid.", "Passwords must have at least one digit."));

        var result = await _useCase.Handle(AValidRequest(), TestToken);

        result.Error!.Code.ShouldBe("request.validationFailed");
        result.Error.Details!["email"].ShouldBe(["Email 'x' is invalid."]);
        result.Error.Details["password"].ShouldBe(["Passwords must have at least one digit."]);
        _emails.ReceivedCalls().ShouldBeEmpty();
    }

    private static RegisterCommand AValidRequest() => new(_email, _password);

    private void GivenTheRegistrationIs(RegistrationStartStatus status) =>
        _pendingRegistrations.StartAsync(_email, _password, Arg.Any<CancellationToken>()).Returns(status switch
        {
            RegistrationStartStatus.CodeIssued => RegistrationStartOutcome.CodeIssued(_registrationId, _code),
            RegistrationStartStatus.AddressTaken => RegistrationStartOutcome.AddressTaken(_registrationId),
            _ => RegistrationStartOutcome.Withheld(_registrationId, _holderId),
        });
}
