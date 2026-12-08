//#if (accessKeys)
using AppTemplate.Application.Auth.Features.AccessKeys.Ports.AccessKeys;
//#endif
using AppTemplate.Application.Auth.Features.Accounts.Ports.AccountAdministration;
using AppTemplate.Application.Auth.Features.Accounts.Ports.SecurityStamps;
using AppTemplate.Application.Auth.Features.Accounts.UseCases.Commands.LockAccount;
using AppTemplate.Application.Auth.Features.SecurityEvents.Ports.SecurityEventLog;
using AppTemplate.Application.Auth.Features.Sessions.Ports.SessionTokens;
using AppTemplate.Application.Auth.UnitTests.TestDoubles;
using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Application.Core.Common.Results;
using NSubstitute;
using Shouldly;
using Xunit;

namespace AppTemplate.Application.Auth.UnitTests.Features.Accounts.UseCases.Commands.LockAccount;

public sealed class LockAccountTests
{
    private static readonly Guid _callerId = Guid.CreateVersion7();
    private static readonly Guid _targetId = Guid.CreateVersion7();

    private readonly IAccountAdministrationService _administration = Substitute.For<IAccountAdministrationService>();
    private readonly ISessionTokensService _sessionTokens = Substitute.For<ISessionTokensService>();
    private readonly ISecurityEventLog _securityEventLog = Substitute.For<ISecurityEventLog>();
    private readonly ISecurityStampService _securityStamps = Substitute.For<ISecurityStampService>();
    //#if (accessKeys)
    private readonly IAccessKeysService _accessKeys = Substitute.For<IAccessKeysService>();
    //#endif

    public LockAccountTests() =>
        _securityStamps.RotateAsync(Guid.Empty, TestToken).ReturnsForAnyArgs(true);

    private static CancellationToken TestToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AnAnonymousCaller_IsRefused()
    {
        var result = await UseCaseFor(StubCurrentUser.Anonymous)
            .Handle(new LockAccountCommand(_targetId), TestToken);

        result.IsFailure.ShouldBeTrue();
        result.Error!.Code.ShouldBe("auth.required");
        _administration.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task AMalformedRequest_NeverReachesTheStore()
    {
        var result = await UseCase().Handle(new LockAccountCommand(Guid.Empty), TestToken);

        result.IsFailure.ShouldBeTrue();
        result.Error!.Type.ShouldBe(ErrorType.Validation);
        _administration.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task ACallerTargetingThemselves_IsRefusedBeforeTouchingTheStore()
    {
        var result = await UseCaseFor(StubCurrentUser.WithId(_callerId))
            .Handle(new LockAccountCommand(_callerId), TestToken);

        result.IsFailure.ShouldBeTrue();
        result.Error!.Code.ShouldBe("auth.lockout.cannotTargetSelf");
        _administration.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task AnUnknownAccount_IsReportedAsNotFound()
    {
        GivenTheOutcomeIs(AccountAdministrationOutcome.NoSuchAccount);

        var result = await UseCase().Handle(new LockAccountCommand(_targetId), TestToken);

        result.IsFailure.ShouldBeTrue();
        result.Error!.Type.ShouldBe(ErrorType.NotFound);
    }

    [Fact]
    public async Task AKnownAccount_Succeeds()
    {
        GivenTheOutcomeIs(AccountAdministrationOutcome.Applied);

        var result = await UseCase().Handle(new LockAccountCommand(_targetId), TestToken);

        result.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task ASuccessfulLock_RevokesEveryRefreshTokenForTheTarget()
    {
        GivenTheOutcomeIs(AccountAdministrationOutcome.Applied);

        await UseCase().Handle(new LockAccountCommand(_targetId), TestToken);

        await _sessionTokens.Received(1).RevokeAllRefreshTokensAsync(_targetId, cancellationToken: Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ASuccessfulLock_RecordsBothTheAdministrativeActionAndTheStampRotation()
    {
        GivenTheOutcomeIs(AccountAdministrationOutcome.Applied);

        await UseCase().Handle(new LockAccountCommand(_targetId), TestToken);

        await _securityEventLog.Received(1).RecordAsync(SecurityEvent.AccountLockedByAdministrator(_targetId));
        await _securityEventLog.Received(1).RecordAsync(SecurityEvent.SecurityStampRotated(_targetId));
    }

    [Fact]
    public async Task AStoreRefusal_RevokesNothing()
    {
        GivenTheOutcomeIs(AccountAdministrationOutcome.Rejected);

        var result = await UseCase().Handle(new LockAccountCommand(_targetId), TestToken);

        result.IsFailure.ShouldBeTrue();
        await _sessionTokens.DidNotReceiveWithAnyArgs().RevokeAllRefreshTokensAsync(Guid.Empty, cancellationToken: Arg.Any<CancellationToken>());
        _securityEventLog.ReceivedCalls().ShouldBeEmpty();
    }

    //#if (accessKeys)
    [Fact]
    public async Task AStampThatCannotTurn_StillLeavesTheAccessKeysRevoked()
    {
        GivenTheOutcomeIs(AccountAdministrationOutcome.Applied);
        _securityStamps.RotateAsync(_targetId, Arg.Any<CancellationToken>())
            .Returns(Task.FromException<bool>(new InvalidOperationException("lost the race twice")));

        await Should.ThrowAsync<InvalidOperationException>(
            () => UseCase().Handle(new LockAccountCommand(_targetId), TestToken).AsTask());

        await _accessKeys.Received(1).RevokeAllAsync(_targetId, Arg.Any<CancellationToken>());
    }

    //#endif
    private void GivenTheOutcomeIs(AccountAdministrationOutcome outcome) =>
        _administration.LockAsync(_targetId, Arg.Any<CancellationToken>()).Returns(outcome);

    private ValidatedHandler<LockAccountCommand, Result> UseCaseFor(ICurrentUser currentUser) =>
        new(
            new LockAccountCommandHandler(
                _administration,
                TheCredentialInvalidationPolicy.Over(_sessionTokens, _securityEventLog, _securityStamps),
                //#if (accessKeys)
                _accessKeys,
                //#endif
                _securityEventLog,
                currentUser).Handle,
            new LockAccountCommandValidator());

    private ValidatedHandler<LockAccountCommand, Result> UseCase() => UseCaseFor(StubCurrentUser.WithId(_callerId));
}
