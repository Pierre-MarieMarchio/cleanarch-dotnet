using System.Data.Common;
using AppTemplate.Api.IntegrationTests.Infrastructure;
using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Domain.Core.Common.Primitives;
using AppTemplate.Domain.Features.TodoLists.Model.Entities;
using AppTemplate.Domain.Features.TodoLists.Model.Events;
using AppTemplate.Domain.Features.TodoLists.Repositories;
using AppTemplate.Infrastructure.Persistence.Common.Contexts;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace AppTemplate.Api.IntegrationTests.Saving;

public sealed class LostCommitAcknowledgementTests(ApiFixture fixture) : IntegrationTestBase(fixture)
{
    private static readonly UserId _owner = UserId.Create(Guid.CreateVersion7());

    [Fact]
    public async Task ACommitWhoseAcknowledgementIsLost_HandsItsEventsToTheScopesNextSave()
    {
        var lostAcknowledgement = new LostAcknowledgement();
        await using var host = Fixture.Factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(
            services => services.ConfigureDbContext<AppDbContext>(
                options => options.AddInterceptors(lostAcknowledgement))));
        var recorded = host.Services.GetRequiredService<RecordedDomainEvents>();

        await using var scope = host.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var list = TodoList.Create(_owner, "Chores", Clock.GetUtcNow());
        scope.ServiceProvider.GetRequiredService<ITodoListRepository>().Add(list);
        lostAcknowledgement.Target = context;

        await Should.ThrowAsync<InvalidOperationException>(
            () => SaveInATransactionAsync(context, unitOfWork),
            "the commit landed, but EF hears of a failure");

        CreatedEvents(recorded, list).ShouldBeEmpty();

        await unitOfWork.SaveChangesAsync(TestToken);

        CreatedEvents(recorded, list).ShouldHaveSingleItem(
            "EF reports the failure as its Commit action, which hands the events back to the tracker for the "
            + "scope's next save; any other name would leave them held for ever");
        (await IsStoredAsync(list.Id)).ShouldBeTrue();
    }

    private static Task SaveInATransactionAsync(AppDbContext context, IUnitOfWork unitOfWork) =>
        context.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            await using var transaction = await context.Database.BeginTransactionAsync(TestToken);

            await unitOfWork.SaveChangesAsync(TestToken);
            await transaction.CommitAsync(TestToken);
        });

    private static List<TodoListCreatedDomainEvent> CreatedEvents(RecordedDomainEvents recorded, TodoList list) =>
        [.. recorded.Of<TodoListCreatedDomainEvent>().Where(created => created.TodoListId == list.Id)];

    private async Task<bool> IsStoredAsync(Guid listId)
    {
        await using var scope = Fixture.Factory.Services.CreateAsyncScope();

        return await scope.ServiceProvider.GetRequiredService<ITodoListRepository>()
            .GetAsync(_owner, listId, TestToken) is not null;
    }

    private sealed class LostAcknowledgement : DbTransactionInterceptor
    {
        public DbContext? Target { get; set; }

        public override async ValueTask<InterceptionResult> TransactionCommittingAsync(
            DbTransaction transaction,
            TransactionEventData eventData,
            InterceptionResult result,
            CancellationToken cancellationToken = default)
        {
            if (Target is null || !ReferenceEquals(eventData.Context, Target))
            {
                return result;
            }

            Target = null;
            await transaction.CommitAsync(cancellationToken);

            throw new InvalidOperationException("Injected: the commit landed and its acknowledgement was lost.");
        }
    }
}
