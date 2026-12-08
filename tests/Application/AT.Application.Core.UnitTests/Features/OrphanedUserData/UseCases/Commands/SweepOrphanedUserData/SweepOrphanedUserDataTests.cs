using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Application.Core.Features.OrphanedUserData.UseCases.Commands.SweepOrphanedUserData;
using AppTemplate.Domain.Core.Common.Primitives;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Shouldly;
using Xunit;

namespace AppTemplate.Application.Core.UnitTests.Features.OrphanedUserData.UseCases.Commands.SweepOrphanedUserData;

public sealed class SweepOrphanedUserDataTests
{
    private const int _pageSize = SweepOrphanedUserDataCommandHandler.OwnersPerPage;

    private static readonly UserId _firstOwner = UserId.Create(Guid.CreateVersion7());
    private static readonly UserId _secondOwner = UserId.Create(Guid.CreateVersion7());
    private static readonly UserId _thirdOwner = UserId.Create(Guid.CreateVersion7());

    private readonly IUserDataErasurePolicy _policy = Substitute.For<IUserDataErasurePolicy>();
    private readonly IUserDataErasurePolicy _nextPolicy = Substitute.For<IUserDataErasurePolicy>();
    private readonly IUserAccountDirectory _accounts = Substitute.For<IUserAccountDirectory>();
    private readonly StubLeaderLease _lease = new();

    private static CancellationToken TestToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task OwnersSpreadOverPages_AreCheckedOncePerPage_AndOnlyTheGoneAreApplied()
    {
        UserId[] owners = [.. Enumerable.Range(0, _pageSize + 2).Select(_ => UserId.Create(Guid.CreateVersion7()))];
        UserId[] gone = [owners[0], owners[_pageSize - 1], owners[^1]];
        GivenThePolicyLists(_policy, owners);
        GivenTheGoneAre(gone);
        GivenThePolicyApplies(_policy);

        var result = await UseCase(_policy).Handle(new SweepOrphanedUserDataCommand(), TestToken);

        result.Value.ShouldBe(gone.Length);
        await _accounts.Received(2).FindMissingAsync(Arg.Any<IReadOnlyList<UserId>>(), Arg.Any<CancellationToken>());
        await _policy.Received(1).ListDataOwnerIdsAsync(owners[_pageSize - 1], _pageSize, Arg.Any<CancellationToken>());
        await _policy.Received(gone.Length).ApplyAsync(Arg.Any<UserId>(), Arg.Any<CancellationToken>());

        foreach (var owner in gone)
        {
            await _policy.Received(1).ApplyAsync(owner, Arg.Any<CancellationToken>());
        }
    }

    [Fact]
    public async Task AnOwnerWhosePolicyAppliedNothing_IsNotCounted()
    {
        GivenThePolicyLists(_policy, _firstOwner, _secondOwner);
        GivenTheGoneAre(_firstOwner, _secondOwner);
        _policy.ApplyAsync(_firstOwner, Arg.Any<CancellationToken>()).Returns(true);
        _policy.ApplyAsync(_secondOwner, Arg.Any<CancellationToken>()).Returns(false);

        var result = await UseCase(_policy).Handle(new SweepOrphanedUserDataCommand(), TestToken);

        result.Value.ShouldBe(1);
    }

    [Fact]
    public async Task AnOwnerWhoseApplicationThrows_IsSkippedAndTheSweepContinues()
    {
        GivenThePolicyLists(_policy, _firstOwner, _secondOwner, _thirdOwner);
        GivenTheGoneAre(_firstOwner, _secondOwner, _thirdOwner);
        GivenThePolicyApplies(_policy);
        _policy.ApplyAsync(_secondOwner, Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("the poisoned owner"));

        var result = await UseCase(_policy).Handle(new SweepOrphanedUserDataCommand(), TestToken);

        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldBe(2);
        await _policy.Received(1).ApplyAsync(_thirdOwner, TestToken);
    }

    [Fact]
    public async Task ADirectoryThatFails_TakesNoOwnerForGone_AndTheNextPolicyIsSwept()
    {
        GivenThePolicyLists(_policy, _firstOwner);
        GivenThePolicyLists(_nextPolicy, _secondOwner);
        GivenTheGoneAre(_firstOwner, _secondOwner);
        _accounts.FindMissingAsync(Arg.Is<IReadOnlyList<UserId>>(page => page.Contains(_firstOwner)), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("the directory is down"));
        GivenThePolicyApplies(_nextPolicy);

        var result = await UseCase(_policy, _nextPolicy).Handle(new SweepOrphanedUserDataCommand(), TestToken);

        result.Value.ShouldBe(1);
        await _policy.DidNotReceive().ApplyAsync(Arg.Any<UserId>(), Arg.Any<CancellationToken>());
        await _nextPolicy.Received(1).ApplyAsync(_secondOwner, TestToken);
    }

    [Fact]
    public async Task AHostThatDoesNotHoldTheLease_AppliesNothingAndReportsZero()
    {
        _lease.HoldsTheLease = false;
        GivenThePolicyLists(_policy, _firstOwner);

        var result = await UseCase(_policy).Handle(new SweepOrphanedUserDataCommand(), TestToken);

        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldBe(0);
        await _policy.DidNotReceive().ListDataOwnerIdsAsync(Arg.Any<UserId?>(), Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task APolicyWithNoOwners_AsksTheDirectoryNothing()
    {
        GivenThePolicyLists(_policy);

        var result = await UseCase(_policy).Handle(new SweepOrphanedUserDataCommand(), TestToken);

        result.Value.ShouldBe(0);
        await _accounts.DidNotReceive().FindMissingAsync(Arg.Any<IReadOnlyList<UserId>>(), Arg.Any<CancellationToken>());
        await _policy.DidNotReceive().ApplyAsync(Arg.Any<UserId>(), Arg.Any<CancellationToken>());
    }

    private static void GivenThePolicyLists(IUserDataErasurePolicy policy, params UserId[] owners) =>
        policy.ListDataOwnerIdsAsync(Arg.Any<UserId?>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(call => PageAfter(owners, call.ArgAt<UserId?>(0), call.ArgAt<int>(1)));

    private static IReadOnlyList<UserId> PageAfter(UserId[] owners, UserId? after, int limit) =>
        [.. owners.Skip(after is null ? 0 : Array.IndexOf(owners, after) + 1).Take(limit)];

    private void GivenTheGoneAre(params UserId[] gone) =>
        _accounts.FindMissingAsync(Arg.Any<IReadOnlyList<UserId>>(), Arg.Any<CancellationToken>())
            .Returns(call => (IReadOnlyList<UserId>)[.. call.Arg<IReadOnlyList<UserId>>().Where(id => gone.Contains(id))]);

    private static void GivenThePolicyApplies(IUserDataErasurePolicy policy) =>
        policy.ApplyAsync(Arg.Any<UserId>(), Arg.Any<CancellationToken>()).Returns(true);

    private SweepOrphanedUserDataCommandHandler UseCase(params IUserDataErasurePolicy[] policies) =>
        new(
            policies,
            _accounts,
            new RegisteredInOrder(policies),
            _lease,
            NullLogger<SweepOrphanedUserDataCommandHandler>.Instance);

    private sealed class RegisteredInOrder(params object[] registrations) : IIsolatedRegistrationRunner
    {
        public Task<TResult> RunAsync<TService, TResult>(
            int position,
            Func<TService, CancellationToken, Task<TResult>> work,
            CancellationToken cancellationToken = default)
            where TService : notnull =>
            work((TService)registrations[position], cancellationToken);
    }

    private sealed class StubLeaderLease : ILeaderLease
    {
        public bool HoldsTheLease { get; set; } = true;

        public async Task<bool> TryRunExclusivelyAsync(
            string leaseName,
            Func<CancellationToken, Task> work,
            CancellationToken cancellationToken = default)
        {
            if (!HoldsTheLease)
            {
                return false;
            }

            await work(cancellationToken);

            return true;
        }
    }
}
