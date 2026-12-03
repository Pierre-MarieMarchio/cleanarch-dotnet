using System.Net;
using System.Net.Http.Json;
using AppTemplate.Api.Features.TodoLists.Contracts.Requests;
using AppTemplate.Api.Features.TodoLists.Contracts.Responses;
using AppTemplate.Api.IntegrationTests.Infrastructure;
using AppTemplate.Domain.Features.TodoLists.Model.Events;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Shouldly;
using Xunit;

namespace AppTemplate.Api.IntegrationTests.TodoLists;

public sealed class DomainEventDispatchTests(ApiFixture fixture) : IntegrationTestBase(fixture)
{
    [Fact]
    public async Task CompletingAnItem_ReachesTheRegisteredConsumer()
    {
        var (client, _, session) = await SignInAsync();
        var listId = await CreateTodoListAsync(client, "Chores");
        var itemId = await AddTodoItemAsync(client, listId, "Do the thing");

        Clock.Advance(TimeSpan.FromMinutes(4));
        var completedAt = Clock.GetUtcNow();

        Fixture.DomainEvents.Clear();

        using var response = await CompleteAsync(client, listId, itemId);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        var received = Fixture.DomainEvents.Of<TodoItemCompletedDomainEvent>().ShouldHaveSingleItem();

        received.TodoListId.ShouldBe(listId);
        received.TodoItemId.ShouldBe(itemId);
        received.OwnerId.Value.ShouldBe(session.UserId);
        received.Title.ShouldBe("Do the thing");
        received.OccurredOn.ShouldBe(completedAt);
    }

    [Fact]
    public async Task CompletingAnItem_RunsTheProductsOwnConsumer()
    {
        var (client, _, _) = await SignInAsync();
        var listId = await CreateTodoListAsync(client, "Chores");
        var itemId = await AddTodoItemAsync(client, listId, "Do the thing");

        Fixture.Logs.Clear();

        using var response = await CompleteAsync(client, listId, itemId);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        var written = Fixture.Logs.Snapshot()
            .Where(record => record.Category.EndsWith("LogTodoItemCompletedConsumer", StringComparison.Ordinal))
            .ToList();

        var record = written.ShouldHaveSingleItem();
        record.Level.ShouldBe(LogLevel.Information);
        record.Message.ShouldContain(itemId.ToString());
        record.Message.ShouldContain(listId.ToString());
    }

    [Fact]
    public async Task EachCompletion_PublishesExactlyOneEvent()
    {
        var (client, _, _) = await SignInAsync();
        var listId = await CreateTodoListAsync(client, "Chores");
        var first = await AddTodoItemAsync(client, listId, "First");
        var second = await AddTodoItemAsync(client, listId, "Second");

        Fixture.DomainEvents.Clear();

        using var completedFirst = await CompleteAsync(client, listId, first);
        completedFirst.StatusCode.ShouldBe(HttpStatusCode.OK);

        using var completedSecond = await CompleteAsync(client, listId, second);
        completedSecond.StatusCode.ShouldBe(HttpStatusCode.OK);

        Fixture.DomainEvents.Of<TodoItemCompletedDomainEvent>().Count.ShouldBe(2);
        Fixture.DomainEvents.Of<TodoItemCompletedDomainEvent>().Select(completed => completed.TodoItemId)
            .ShouldBe([first, second], ignoreOrder: true);
    }

    [Fact]
    public async Task ARefusedCompletion_PublishesNothing()
    {
        var (client, _, _) = await SignInAsync();
        var listId = await CreateTodoListAsync(client, "Chores");
        var itemId = await AddTodoItemAsync(client, listId, "Do the thing");

        string stale = await ReadETagAsync(client, listId);
        using var renamed = await client.PutAsJsonAsync(
            $"{TodoListsRoute}/{listId}",
            new RenameTodoListRequest("Renamed by somebody else"),
            TestToken);
        renamed.StatusCode.ShouldBe(HttpStatusCode.OK);

        Fixture.DomainEvents.Clear();

        using var refused = await CompleteAsync(client, listId, itemId, stale);
        refused.StatusCode.ShouldBe(HttpStatusCode.PreconditionFailed);

        Fixture.DomainEvents.Of<TodoItemCompletedDomainEvent>().ShouldBeEmpty();
    }

    [Fact]
    public async Task CompletingACompletedItem_PublishesNothingAndKeepsTheVersion()
    {
        var (client, _, _) = await SignInAsync();
        var listId = await CreateTodoListAsync(client, "Chores");
        var itemId = await AddTodoItemAsync(client, listId, "Do the thing");

        var firstCompletion = Clock.GetUtcNow();
        using var completed = await CompleteAsync(client, listId, itemId);
        completed.StatusCode.ShouldBe(HttpStatusCode.OK);

        string tagAfterTheCompletion = await ReadETagAsync(client, listId);
        Clock.Advance(TimeSpan.FromMinutes(4));
        Fixture.DomainEvents.Clear();

        using var again = await CompleteAsync(client, listId, itemId);
        again.StatusCode.ShouldBe(HttpStatusCode.OK);

        (await ApiJson.ReadAsync<TodoItemResponse>(again, TestToken)).CompletedAt.ShouldBe(firstCompletion);
        Fixture.DomainEvents.Of<TodoItemCompletedDomainEvent>().ShouldBeEmpty();
        (await ReadETagAsync(client, listId)).ShouldBe(tagAfterTheCompletion);
    }

    [Fact]
    public async Task WhenTheConsumerHasRun_TheChangeIsAlreadyCommitted()
    {
        var (client, _, session) = await SignInAsync();
        var listId = await CreateTodoListAsync(client, "Chores");
        var itemId = await AddTodoItemAsync(client, listId, "Do the thing");

        using var response = await CompleteAsync(client, listId, itemId);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        Fixture.DomainEvents.Of<TodoItemCompletedDomainEvent>().ShouldHaveSingleItem();

        await using var scope = Fixture.Factory.Services.CreateAsyncScope();

        var stored = await LoadTodoListAsync(scope.ServiceProvider, session.UserId, listId);

        stored.Items.Single(item => item.Id == itemId).CompletedAt.ShouldNotBeNull();
    }

    [Fact]
    public async Task AnEventWithNoConsumer_IsHarmless()
    {
        var (client, _, _) = await SignInAsync();

        var listId = await CreateTodoListAsync(client, "Nobody listens");

        listId.ShouldNotBe(Guid.Empty);
        Fixture.DomainEvents.Of<TodoItemCompletedDomainEvent>().ShouldBeEmpty();
    }

    private static Task<HttpResponseMessage> CompleteAsync(
        HttpClient client,
        Guid listId,
        Guid itemId,
        string? ifMatch = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"{TodoListsRoute}/{listId}/items/{itemId}/complete");

        if (ifMatch is not null)
        {
            request.Headers.TryAddWithoutValidation("If-Match", ifMatch);
        }

        return client.SendAsync(request, TestToken);
    }
}
