using AppTemplate.Application.Auth.Features.Passkeys.Ports.Passkeys;
using AppTemplate.Application.Auth.Features.Passkeys.UseCases.Commands.CompletePasskeyRegistration;
using AppTemplate.Application.Auth.Features.SecurityEvents.Ports.SecurityEventLog;
using AppTemplate.Application.Auth.UnitTests.TestDoubles;
using AppTemplate.Application.Core.Common.Results;
using NSubstitute;
using Shouldly;
using Xunit;

namespace AppTemplate.Application.Auth.UnitTests.Features.Passkeys.UseCases.Commands.CompletePasskeyRegistration;

public sealed class CompletePasskeyRegistrationTests
{
    private static readonly Guid _callerId = Guid.CreateVersion7();
    private static readonly DateTimeOffset _now = TheClock.DefaultInstant;

    private readonly IPasskeyService _passkeys = Substitute.For<IPasskeyService>();
    private readonly ISecurityEventLog _securityEventLog = Substitute.For<ISecurityEventLog>();

    private static CancellationToken TestToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AnAnonymousCaller_IsRefused()
    {
        var result = await UseCaseFor(StubCurrentUser.Anonymous).Handle(ARequest(), TestToken);

        result.IsFailure.ShouldBeTrue();
        result.Error!.Code.ShouldBe("auth.required");
        _passkeys.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task ABlankCredential_NeverReachesThePasskeyPort()
    {
        var result = await UseCase().Handle(
            new CompletePasskeyRegistrationCommand("", "the-state", null, TheReAuthenticationPolicy.Password, null), TestToken);

        result.IsFailure.ShouldBeTrue();
        result.Error!.Type.ShouldBe(ErrorType.Validation);
        _passkeys.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task ARefusedProof_NeverReachesThePasskeyPort()
    {
        var result = await UseCase().Handle(
            new CompletePasskeyRegistrationCommand("the-credential", "the-state", null, "not it", null), TestToken);

        result.Error!.Details!.Keys.ShouldBe(["currentPassword"]);
        await _passkeys.DidNotReceiveWithAnyArgs().CompleteRegistrationAsync(
            Guid.Empty, "", "", null, cancellationToken: Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ACeremonyThatDoesNotVerify_IsRefused_AndRecordsNothing()
    {
        _passkeys.CompleteRegistrationAsync(_callerId, "the-credential", "the-state", null, Arg.Any<CancellationToken>())
            .Returns(PasskeyRegistrationOutcome.InvalidCeremony());

        var result = await UseCase().Handle(ARequest(), TestToken);

        result.IsFailure.ShouldBeTrue();
        result.Error!.Details!.Keys.ShouldBe(["credential"]);
        _securityEventLog.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task ARegistrationThatFindsNoAccount_IsRefusedAsUnauthenticated()
    {
        _passkeys.CompleteRegistrationAsync(_callerId, "the-credential", "the-state", null, Arg.Any<CancellationToken>())
            .Returns(PasskeyRegistrationOutcome.NoSuchAccount());

        var result = await UseCase().Handle(ARequest(), TestToken);

        result.IsFailure.ShouldBeTrue();
        result.Error!.Code.ShouldBe("auth.required");
        _securityEventLog.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task AStoreRefusal_IsReported_AndRecordsNothing()
    {
        _passkeys.CompleteRegistrationAsync(_callerId, "the-credential", "the-state", null, Arg.Any<CancellationToken>())
            .Returns(PasskeyRegistrationOutcome.StoreRejected());

        var result = await UseCase().Handle(ARequest(), TestToken);

        result.IsFailure.ShouldBeTrue();
        result.Error!.Code.ShouldBe("auth.passkey.registrationRejected");
        _securityEventLog.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task AVerifiedCeremonyOnAPasswordAccount_ReturnsTheCredentialAndRecordsTheFact()
    {
        var stored = new PasskeyCredential([1, 2, 3], "YubiKey 5", _now);
        _passkeys.CompleteRegistrationAsync(_callerId, "the-credential", "the-state", null, Arg.Any<CancellationToken>())
            .Returns(PasskeyRegistrationOutcome.Registered(stored));

        var result = await UseCase().Handle(ARequest(), TestToken);

        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldBe(stored);
        await _securityEventLog.Received(1).RecordAsync(
            Arg.Is<SecurityEvent>(e => e.Kind == SecurityEventKind.PasskeyRegistered && e.UserId == _callerId));
    }

    private static CompletePasskeyRegistrationCommand ARequest() =>
        new("the-credential", "the-state", null, TheReAuthenticationPolicy.Password, null);

    private ValidatedHandler<CompletePasskeyRegistrationCommand, Result<PasskeyCredential>> UseCase() => UseCaseFor(StubCurrentUser.WithId(_callerId));

    private ValidatedHandler<CompletePasskeyRegistrationCommand, Result<PasskeyCredential>> UseCaseFor(StubCurrentUser caller) =>
        new(new CompletePasskeyRegistrationCommandHandler(_passkeys,
            TheReAuthenticationPolicy.OverAPasswordAccount(_callerId),
            _securityEventLog,
            caller).Handle, new CompletePasskeyRegistrationCommandValidator());
}
