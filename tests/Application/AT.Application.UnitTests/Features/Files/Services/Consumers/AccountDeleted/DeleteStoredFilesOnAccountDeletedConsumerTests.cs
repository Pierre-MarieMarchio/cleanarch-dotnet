using AppTemplate.Application.Core.Common.Events;
using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Application.Features.Files.Ports.FileContentStore;
using AppTemplate.Application.Features.Files.Ports.StoredFileQueries;
using AppTemplate.Application.Features.Files.Services.Consumers.AccountDeleted;
using AppTemplate.Application.UnitTests.TestDoubles;
using AppTemplate.Domain.Core.Common.Primitives;
using AppTemplate.Domain.Features.Files.Model.Entities;
using AppTemplate.Domain.Features.Files.Model.Events;
using AppTemplate.Domain.Features.Files.Repositories;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Shouldly;
using Xunit;

namespace AppTemplate.Application.UnitTests.Features.Files.Services.Consumers.AccountDeleted;

public sealed class DeleteStoredFilesOnAccountDeletedConsumerTests
{
    private static readonly UserId _ownerId = UserId.Create(Guid.CreateVersion7());
    private static readonly UserId _cursor = UserId.Create(Guid.CreateVersion7());

    private readonly IStoredFileRepository _repository = Substitute.For<IStoredFileRepository>();
    private readonly IStoredFileQueries _queries = Substitute.For<IStoredFileQueries>();
    private readonly IUserAccountDirectory _accounts = Substitute.For<IUserAccountDirectory>();
    private readonly IFileContentStore _content = Substitute.For<IFileContentStore>();
    private readonly IUnitOfWork _unitOfWork = Substitute.For<IUnitOfWork>();
    private readonly TimeProvider _timeProvider = TheClock.Start();

    private static CancellationToken TestToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task TheOwnersFiles_AreRemovedAnnouncingTheirBytesAndCommitted()
    {
        var pending = AStoredFile.PendingOwnedBy(_ownerId);
        var available = AStoredFile.AvailableOwnedBy(_ownerId);
        GivenTheOwnerHolds(pending, available);

        bool applied = await Consumer().ApplyAsync(_ownerId, TestToken);

        applied.ShouldBeTrue();
        _accounts.ReceivedCalls().ShouldBeEmpty();
        _repository.Received(1).Remove(pending);
        _repository.Received(1).Remove(available);
        pending.DomainEvents.OfType<StoredFileDeletedDomainEvent>().ShouldHaveSingleItem().OwnerDeleted.ShouldBeTrue();
        available.DomainEvents.OfType<StoredFileDeletedDomainEvent>().ShouldHaveSingleItem().OwnerDeleted.ShouldBeTrue();
        await _unitOfWork.Received(1).SaveChangesAsync(TestToken);
    }

    [Fact]
    public async Task TheOwnersContent_IsReclaimedInOneBatchOnceTheRowsAreGone()
    {
        var pending = AStoredFile.PendingOwnedBy(_ownerId);
        var available = AStoredFile.AvailableOwnedBy(_ownerId);
        GivenTheOwnerHolds(pending, available);

        await Consumer().ApplyAsync(_ownerId, TestToken);

        Received.InOrder(() =>
        {
            _unitOfWork.SaveChangesAsync(TestToken);
            _content.DeleteManyAsync(
                Arg.Is<IReadOnlyCollection<string>>(keys =>
                    keys.Order().SequenceEqual(new[] { pending.ObjectKey.Value, available.ObjectKey.Value }.Order())),
                TestToken);
        });
        await _content.DidNotReceiveWithAnyArgs().DeleteAsync(default!, TestToken);
    }

    [Fact]
    public async Task AStoreThatRefusesTheBatch_LeavesTheContentToTheOrphanSweep()
    {
        GivenTheOwnerHolds(AStoredFile.AvailableOwnedBy(_ownerId));
        _content.DeleteManyAsync(Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("the store is having a moment"));

        (await Consumer().ApplyAsync(_ownerId, TestToken)).ShouldBeTrue();
    }

    [Fact]
    public async Task AnAccountThatExistsAgain_KeepsItsFiles()
    {
        GivenTheAccountIsBack();
        GivenTheOwnerHolds(AStoredFile.PendingOwnedBy(_ownerId));

        await Consumer().ConsumeAsync(new UserAccountDeleted(_ownerId, DateTimeOffset.UtcNow), TestToken);

        _repository.ReceivedCalls().ShouldBeEmpty();
        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AnOwnerWithNoFilesLeft_CommitsNothing()
    {
        GivenTheOwnerHolds();

        bool applied = await Consumer().ApplyAsync(_ownerId, TestToken);

        applied.ShouldBeFalse();
        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task TheSweepsOwnerListing_IsTheQueriesPortsAnswer()
    {
        _queries.ListDataOwnerIdsAsync(_cursor, 50, Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<UserId>)[_ownerId]);

        var owners = await Consumer().ListDataOwnerIdsAsync(_cursor, 50, TestToken);

        owners.ShouldBe([_ownerId]);
    }

    [Fact]
    public async Task TheEventFace_AppliesThePolicyToTheEventsOwner()
    {
        var file = AStoredFile.PendingOwnedBy(_ownerId);
        GivenTheAccountIsGone();
        GivenTheOwnerHolds(file);

        await Consumer().ConsumeAsync(new UserAccountDeleted(_ownerId, DateTimeOffset.UtcNow), TestToken);

        _repository.Received(1).Remove(file);
    }

    private void GivenTheAccountIsGone() =>
        _accounts.ExistsAsync(_ownerId, Arg.Any<CancellationToken>()).Returns(false);

    private void GivenTheAccountIsBack() =>
        _accounts.ExistsAsync(_ownerId, Arg.Any<CancellationToken>()).Returns(true);

    private void GivenTheOwnerHolds(params StoredFile[] files) =>
        _repository.GetForOwnerAsync(_ownerId, Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<StoredFile>)[.. files]);

    private DeleteStoredFilesOnAccountDeletedConsumer Consumer() =>
        new(
            _repository,
            _queries,
            _accounts,
            _content,
            _unitOfWork,
            _timeProvider,
            NullLogger<DeleteStoredFilesOnAccountDeletedConsumer>.Instance);
}
