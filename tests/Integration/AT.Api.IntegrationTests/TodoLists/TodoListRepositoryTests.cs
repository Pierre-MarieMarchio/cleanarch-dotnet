using AppTemplate.Api.IntegrationTests.Infrastructure;
using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Domain.Core.Common.Primitives;
using AppTemplate.Domain.Features.TodoLists.Model.Entities;
using AppTemplate.Domain.Features.TodoLists.Repositories;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace AppTemplate.Api.IntegrationTests.TodoLists;

public sealed class TodoListRepositoryTests(ApiFixture fixture) : IntegrationTestBase(fixture)
{
    private static readonly UserId _owner = UserId.Create(Guid.CreateVersion7());

    [Fact]
    public async Task ARemovedList_StaysRemovedForTheRestOfTheScope()
    {
        var listId = await AStoredListAsync();

        await using var scope = Fixture.Factory.Services.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<ITodoListRepository>();

        var list = await repository.GetAsync(_owner, listId, TestToken);
        repository.Remove(list.ShouldNotBeNull());

        (await repository.GetAsync(_owner, listId, TestToken)).ShouldBeNull(
            "the scope removed it: reloading the row it has not deleted yet would hand back a live list");
    }

    [Fact]
    public async Task AListRead_OmitsAListTheScopeRemoved()
    {
        var listId = await AStoredListAsync();

        await using var scope = Fixture.Factory.Services.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<ITodoListRepository>();

        repository.Remove((await repository.GetAsync(_owner, listId, TestToken)).ShouldNotBeNull());

        (await repository.GetForOwnerAsync(_owner, TestToken)).ShouldNotContain(
            list => list.Id == listId,
            "the scope removed it: the row it has not deleted yet must not come back through a list");
    }

    [Fact]
    public async Task AListRead_HandsBackTheListTheScopeAlreadyChanged()
    {
        var listId = await AStoredListAsync();

        await using (var scope = Fixture.Factory.Services.CreateAsyncScope())
        {
            var repository = scope.ServiceProvider.GetRequiredService<ITodoListRepository>();
            var list = (await repository.GetAsync(_owner, listId, TestToken)).ShouldNotBeNull();
            list.Rename("Errands");

            (await repository.GetForOwnerAsync(_owner, TestToken)).ShouldContain(
                listed => ReferenceEquals(listed, list),
                "a fresh copy of the row would replace the changed list, and the save would write the copy");

            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(TestToken);
        }

        await using var reading = Fixture.Factory.Services.CreateAsyncScope();
        var stored = await reading.ServiceProvider.GetRequiredService<ITodoListRepository>()
            .GetAsync(_owner, listId, TestToken);

        stored.ShouldNotBeNull().Name.Value.ShouldBe("Errands");
    }

    private async Task<Guid> AStoredListAsync()
    {
        await using var scope = Fixture.Factory.Services.CreateAsyncScope();
        var list = TodoList.Create(_owner, "Chores", Clock.GetUtcNow());

        scope.ServiceProvider.GetRequiredService<ITodoListRepository>().Add(list);
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(TestToken);

        return list.Id;
    }
}
