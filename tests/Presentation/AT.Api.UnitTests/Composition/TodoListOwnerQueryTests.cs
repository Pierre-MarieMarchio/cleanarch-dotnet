using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Application.Features.TodoLists.Ports.TodoItemQueries;
using AppTemplate.Domain.Core.Common.Primitives;
using AppTemplate.Domain.Features.TodoLists.Model.Entities;
using AppTemplate.Domain.Features.TodoLists.Repositories;
using AppTemplate.Infrastructure.Persistence.Common.Contexts;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace AppTemplate.Api.UnitTests.Composition;

public sealed class TodoListOwnerQueryTests
{
    private static readonly UserId _owner = UserId.Create(Guid.CreateVersion7());
    private static readonly UserId _stranger = UserId.Create(Guid.CreateVersion7());

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task TheOwnersRead_LoadsTheList()
    {
        await using var host = await SqliteSavingHost.StartAsync(Token);
        var listId = await AListOfTheOwnerAsync(host);

        await using var scope = host.RequestScope(_owner.Value);
        var services = scope.ServiceProvider;

        var loaded = await services.GetRequiredService<ITodoListRepository>().GetAsync(_owner, listId, Token);

        loaded.ShouldNotBeNull().Id.ShouldBe(listId);
        services.GetRequiredService<AppDbContext>().ChangeTracker.Entries().ShouldNotBeEmpty(
            "a loaded list is tracked, which is what lets the stranger's read below show that no row came back");
    }

    [Fact]
    public async Task AStrangersRead_FindsNothing_AndBringsNoRowIntoTheContext()
    {
        await using var host = await SqliteSavingHost.StartAsync(Token);
        var listId = await AListOfTheOwnerAsync(host);

        await using var scope = host.RequestScope(_stranger.Value);
        var services = scope.ServiceProvider;

        var loaded = await services.GetRequiredService<ITodoListRepository>().GetAsync(_stranger, listId, Token);

        loaded.ShouldBeNull();
        services.GetRequiredService<AppDbContext>().ChangeTracker.Entries().ShouldBeEmpty(
            "the owner is in the query, so the database never returned the owner's row to the stranger");
    }

    [Fact]
    public async Task AListAlreadyLoadedInTheScope_IsNotHandedToAnotherOwner()
    {
        await using var host = await SqliteSavingHost.StartAsync(Token);
        var listId = await AListOfTheOwnerAsync(host);

        await using var scope = host.RequestScope(_owner.Value);
        var repository = scope.ServiceProvider.GetRequiredService<ITodoListRepository>();

        (await repository.GetAsync(_owner, listId, Token)).ShouldNotBeNull();

        (await repository.GetAsync(_stranger, listId, Token)).ShouldBeNull(
            "the identity map answers with the owner's predicate too");
    }

    [Fact]
    public async Task AnItemsSummary_IsReadForItsOwnerOnly()
    {
        await using var host = await SqliteSavingHost.StartAsync(Token);
        var list = TodoList.Create(_owner, "Groceries", DateTimeOffset.UtcNow);
        var itemId = list.AddItem("Milk", null);
        await AddAsync(host, list);

        await using var scope = host.BackgroundScope();
        var summaries = await scope.ServiceProvider.GetRequiredService<ITodoItemQueries>().GetSummariesAsync(
            [new OwnedTodoItem(_owner, itemId), new OwnedTodoItem(_stranger, itemId)],
            Token);

        summaries.ShouldHaveSingleItem().Key.ShouldBe(
            new OwnedTodoItem(_owner, itemId),
            "a stranger's reminder on the owner's item must not carry its title into a mail");
    }

    private static async Task<Guid> AListOfTheOwnerAsync(SqliteSavingHost host)
    {
        var list = TodoList.Create(_owner, "Groceries", DateTimeOffset.UtcNow);
        await AddAsync(host, list);

        return list.Id;
    }

    private static async Task AddAsync(SqliteSavingHost host, TodoList list)
    {
        await using var scope = host.RequestScope(_owner.Value);

        scope.ServiceProvider.GetRequiredService<ITodoListRepository>().Add(list);
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(Token);
    }
}
