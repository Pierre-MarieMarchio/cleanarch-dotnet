using AppTemplate.Application.Auth.Common.Policies;
using AppTemplate.Application.Auth.Features.Accounts.Ports.UnconfirmedAccounts;
using AppTemplate.Application.Auth.Features.Accounts.UseCases.Commands.PurgeUnconfirmedAccounts;
using AppTemplate.Application.Auth.Features.SecurityEvents.Ports.SecurityEventLog;
using AppTemplate.Application.Auth.UnitTests.TestDoubles;
using AppTemplate.Application.Core.Common.Events;
using AppTemplate.Application.Core.Common.Ports;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using Shouldly;
using Xunit;

namespace AppTemplate.Application.Auth.UnitTests.Features.Accounts.UseCases.Commands.PurgeUnconfirmedAccounts;

public sealed class PurgeUnconfirmedAccountsTests
{
    private static readonly Guid _first = Guid.CreateVersion7();
    private static readonly Guid _second = Guid.CreateVersion7();

    private readonly IUnconfirmedAccounts _unconfirmedAccounts = Substitute.For<IUnconfirmedAccounts>();
    private readonly ISecurityEventLog _securityEventLog = Substitute.For<ISecurityEventLog>();
    private readonly IDomainEventPublisher _domainEvents = Substitute.For<IDomainEventPublisher>();
    private readonly FakeTimeProvider _clock = TheClock.Start();

    private static CancellationToken TestToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task EveryDeletedAccount_IsRecordedAndAnnounced_AndCounted()
    {
        GivenTheUnconfirmedAccountsAre(_first, _second);
        GivenDeleting(_first, succeeds: true);
        GivenDeleting(_second, succeeds: true);

        var result = await UseCase().Handle(new PurgeUnconfirmedAccountsCommand(), TestToken);

        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldBe(2);
        await _securityEventLog.Received(1).RecordAsync(SecurityEvent.AccountDeleted(_first));
        await _securityEventLog.Received(1).RecordAsync(SecurityEvent.AccountDeleted(_second));
        await _domainEvents.Received(1).PublishAsync(
            Arg.Is<UserAccountDeleted>(fact => fact.UserId.Value == _first && fact.OccurredAt == _clock.GetUtcNow()),
            Arg.Any<CancellationToken>());
        await _domainEvents.Received(1).PublishAsync(
            Arg.Is<UserAccountDeleted>(fact => fact.UserId.Value == _second),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AnAccountThePortDidNotDelete_IsNeitherRecordedNorAnnounced_NorCounted()
    {
        GivenTheUnconfirmedAccountsAre(_first, _second);
        GivenDeleting(_first, succeeds: false);
        GivenDeleting(_second, succeeds: true);

        var result = await UseCase().Handle(new PurgeUnconfirmedAccountsCommand(), TestToken);

        result.Value.ShouldBe(1);
        await _securityEventLog.DidNotReceive().RecordAsync(SecurityEvent.AccountDeleted(_first));
        await _domainEvents.DidNotReceive().PublishAsync(
            Arg.Is<UserAccountDeleted>(fact => fact.UserId.Value == _first),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task TheAnnouncement_FollowsTheDeletion()
    {
        GivenTheUnconfirmedAccountsAre(_first);
        GivenDeleting(_first, succeeds: true);

        await UseCase().Handle(new PurgeUnconfirmedAccountsCommand(), TestToken);

        Received.InOrder(() =>
        {
            _unconfirmedAccounts.DeleteAsync(_first, Arg.Any<CancellationToken>());
            _securityEventLog.RecordAsync(SecurityEvent.AccountDeleted(_first));
            _domainEvents.PublishAsync(Arg.Any<UserAccountDeleted>(), Arg.Any<CancellationToken>());
        });
    }

    [Fact]
    public async Task NoUnconfirmedAccount_DeletesNothing()
    {
        GivenTheUnconfirmedAccountsAre();

        var result = await UseCase().Handle(new PurgeUnconfirmedAccountsCommand(), TestToken);

        result.Value.ShouldBe(0);
        _securityEventLog.ReceivedCalls().ShouldBeEmpty();
        _domainEvents.ReceivedCalls().ShouldBeEmpty();
    }

    private void GivenTheUnconfirmedAccountsAre(params Guid[] userIds) =>
        _unconfirmedAccounts.ListAsync(Arg.Any<CancellationToken>()).Returns(userIds);

    private void GivenDeleting(Guid userId, bool succeeds) =>
        _unconfirmedAccounts.DeleteAsync(userId, Arg.Any<CancellationToken>()).Returns(succeeds);

    private PurgeUnconfirmedAccountsCommandHandler UseCase() =>
        new(_unconfirmedAccounts, new AccountDeletionPolicy(_securityEventLog, _domainEvents, _clock));
}
