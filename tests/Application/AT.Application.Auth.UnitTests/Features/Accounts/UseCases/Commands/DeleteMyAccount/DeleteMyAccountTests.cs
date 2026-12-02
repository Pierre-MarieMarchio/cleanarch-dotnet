using AppTemplate.Application.Auth.Features.Accounts.Ports.Accounts;
using AppTemplate.Application.Auth.Features.Accounts.UseCases.Commands.DeleteMyAccount;
using AppTemplate.Application.Auth.Features.SecurityEvents.Ports.SecurityEventLog;
using AppTemplate.Application.Auth.UnitTests.TestDoubles;
using AppTemplate.Application.Core.Common.Events;
using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Application.Core.Common.Results;
using NSubstitute;
using Shouldly;
using Xunit;

namespace AppTemplate.Application.Auth.UnitTests.Features.Accounts.UseCases.Commands.DeleteMyAccount;

public sealed class DeleteMyAccountTests
{
    private static readonly Guid _callerId = Guid.CreateVersion7();
    private static readonly DateTimeOffset _now = TheClock.DefaultInstant;

    private readonly IAccountsService _accounts = Substitute.For<IAccountsService>();
    private readonly ISecurityEventLog _securityEventLog = Substitute.For<ISecurityEventLog>();
    private readonly IDomainEventPublisher _domainEvents = Substitute.For<IDomainEventPublisher>();
    private readonly TimeProvider _timeProvider = TheClock.Start();

    private static CancellationToken TestToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AnAnonymousCaller_IsRefused()
    {
        var result = await UseCaseFor(StubCurrentUser.Anonymous)
            .Handle(new DeleteMyAccountCommand(null, null), TestToken);

        result.IsFailure.ShouldBeTrue();
        result.Error!.Code.ShouldBe("auth.required");
        _accounts.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task ARefusedProof_DeletesNothing()
    {
        var result = await UseCase().Handle(new DeleteMyAccountCommand("not it", null), TestToken);

        result.Error!.Details!.Keys.ShouldBe(["currentPassword"]);
        await _accounts.DidNotReceive().DeleteAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
        _domainEvents.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task ADeletionThatFindsNoAccount_IsRefusedAsUnauthenticated()
    {
        _accounts.DeleteAsync(_callerId, Arg.Any<CancellationToken>())
            .Returns(AccountDeletionOutcome.NoSuchAccount);

        var result = await UseCase().Handle(AProvedRequest(), TestToken);

        result.IsFailure.ShouldBeTrue();
        result.Error!.Code.ShouldBe("auth.required");
    }

    [Fact]
    public async Task AStoreRefusal_IsReportedAndPublishesNothing()
    {
        _accounts.DeleteAsync(_callerId, Arg.Any<CancellationToken>())
            .Returns(AccountDeletionOutcome.Rejected);

        var result = await UseCase().Handle(AProvedRequest(), TestToken);

        result.IsFailure.ShouldBeTrue();
        result.Error!.Code.ShouldBe("auth.account.deletionRejected");
        _securityEventLog.ReceivedCalls().ShouldBeEmpty();
        _domainEvents.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task ASuccessfulDeletion_RecordsTheFactAndPublishesIt()
    {
        _accounts.DeleteAsync(_callerId, Arg.Any<CancellationToken>())
            .Returns(AccountDeletionOutcome.Deleted);

        await UseCase().Handle(AProvedRequest(), TestToken);

        await _securityEventLog.Received(1).RecordAsync(SecurityEvent.AccountSelfDeleted(_callerId));
        await _domainEvents.Received(1).PublishAsync(
            Arg.Is<UserAccountDeleted>(fact =>
                fact.UserId.Value == _callerId && fact.OccurredAt == _now),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task TheFactIsPublished_OnlyAfterTheDeletionCommitted()
    {
        _accounts.DeleteAsync(_callerId, Arg.Any<CancellationToken>())
            .Returns(AccountDeletionOutcome.Deleted);

        await UseCase().Handle(AProvedRequest(), TestToken);

        Received.InOrder(async () =>
        {
            await _accounts.DeleteAsync(_callerId, Arg.Any<CancellationToken>());
            await _domainEvents.PublishAsync(Arg.Any<UserAccountDeleted>(), Arg.Any<CancellationToken>());
        });
    }

    private static DeleteMyAccountCommand AProvedRequest() => new(TheReAuthenticationPolicy.Password, null);

    private ValidatedHandler<DeleteMyAccountCommand, Result> UseCaseFor(ICurrentUser currentUser) =>
        new(new DeleteMyAccountCommandHandler(_accounts,
            TheReAuthenticationPolicy.OverAPasswordAccount(_callerId, _accounts),
            _securityEventLog,
            _domainEvents,
            currentUser,
            _timeProvider).Handle, new DeleteMyAccountCommandValidator());

    private ValidatedHandler<DeleteMyAccountCommand, Result> UseCase() => UseCaseFor(StubCurrentUser.WithId(_callerId));
}
