using System.Net;
using System.Net.Http.Json;
using AppTemplate.Api.Features.Reminders.Contracts.Requests;
using AppTemplate.Api.Features.Reminders.Contracts.Responses;
using AppTemplate.Api.IntegrationTests.Infrastructure;
using AppTemplate.Domain.Features.Reminders.Model.Entities;
using Shouldly;
using Xunit;

namespace AppTemplate.Api.IntegrationTests.Reminders;

public sealed class ReminderLifecycleTests(ApiFixture fixture) : RemindersTestBase(fixture)
{
    [Fact]
    public async Task ADueDate_SentWithANonZeroOffset_IsStoredAndAnsweredAsTheSameInstantInUtc()
    {
        var (client, _, _) = await SignInAsync();
        var listId = await CreateTodoListAsync(client, "Chores");
        var itemId = await AddTodoItemAsync(client, listId, "Water the plants");
        var dueAt = Clock.GetUtcNow().AddDays(1);

        var created = await ScheduleReminderAsync(client, listId, itemId, dueAt.ToOffset(TimeSpan.FromHours(2)));

        created.DueAt.Offset.ShouldBe(TimeSpan.Zero);
        created.DueAt.ShouldBe(dueAt);

        var read = (await GetRemindersForItemAsync(client, listId, itemId)).Reminders.ShouldHaveSingleItem();
        read.DueAt.Offset.ShouldBe(TimeSpan.Zero);
        read.DueAt.ShouldBe(dueAt);

        var newDueAt = dueAt.AddDays(1);
        using var rescheduled = await RescheduleAsync(client, created.Id, newDueAt.ToOffset(TimeSpan.FromHours(-5)));
        rescheduled.StatusCode.ShouldBe(HttpStatusCode.OK);

        var afterwards = await ApiJson.ReadAsync<ReminderResponse>(rescheduled, TestToken);
        afterwards.DueAt.Offset.ShouldBe(TimeSpan.Zero);
        afterwards.DueAt.ShouldBe(newDueAt);
    }

    [Fact]
    public async Task SchedulingReadingReschedulingAndCancelling_FollowsTheFullHttpLifecycle()
    {
        var (client, _, _) = await SignInAsync();
        var listId = await CreateTodoListAsync(client, "Chores");
        var itemId = await AddTodoItemAsync(client, listId, "Water the plants");

        var dueAt = Clock.GetUtcNow().AddDays(1);

        using var scheduled = await client.PostAsJsonAsync(
            $"{TodoListsRoute}/{listId}/items/{itemId}/reminders",
            new ScheduleReminderRequest(dueAt),
            TestToken);

        scheduled.StatusCode.ShouldBe(HttpStatusCode.Created);
        scheduled.Headers.ETag.ShouldNotBeNull();
        scheduled.Headers.Location.ShouldNotBeNull();

        var created = await ApiJson.ReadAsync<ReminderResponse>(scheduled, TestToken);
        scheduled.Headers.Location!.ToString().ShouldEndWith($"{RemindersRoute}/{created.Id}");
        created.TodoListId.ShouldBe(listId);
        created.TodoItemId.ShouldBe(itemId);
        created.DueAt.ShouldBe(dueAt);
        created.Status.ShouldBe("pending");
        created.NotifiedAt.ShouldBeNull();

        string etagAfterScheduling = scheduled.Headers.ETag!.ToString();

        using var located = await client.GetAsync(scheduled.Headers.Location, TestToken);
        located.StatusCode.ShouldBe(HttpStatusCode.OK, "the Location of a schedule names the reminder it created");
        located.Headers.ETag!.ToString().ShouldBe(etagAfterScheduling);
        (await ApiJson.ReadAsync<ReminderResponse>(located, TestToken)).ShouldBe(created);

        (await GetRemindersForItemAsync(client, listId, itemId)).Reminders
            .ShouldHaveSingleItem().Id.ShouldBe(created.Id);

        var newDueAt = dueAt.AddDays(1);

        using var staleReschedule = await RescheduleAsync(client, created.Id, newDueAt, "\"not-the-current-one\"");
        staleReschedule.StatusCode.ShouldBe(HttpStatusCode.PreconditionFailed);
        (await ApiJson.ReadProblemAsync(staleReschedule, TestToken)).Code.ShouldBe("precondition.failed");

        (await GetRemindersForItemAsync(client, listId, itemId)).Reminders.Single().DueAt.ShouldBe(dueAt);

        using var rescheduled = await RescheduleAsync(client, created.Id, newDueAt, etagAfterScheduling);
        rescheduled.StatusCode.ShouldBe(HttpStatusCode.OK);
        rescheduled.Headers.ETag.ShouldNotBeNull();
        rescheduled.Headers.ETag!.ToString().ShouldNotBe(
            etagAfterScheduling,
            "a validator that survived a write would let the next stale request through.");

        var afterReschedule = await ApiJson.ReadAsync<ReminderResponse>(rescheduled, TestToken);
        afterReschedule.DueAt.ShouldBe(newDueAt);
        afterReschedule.Status.ShouldBe("pending");

        string etagAfterReschedule = rescheduled.Headers.ETag!.ToString();

        using var staleCancel = await CancelAsync(client, created.Id, etagAfterScheduling);
        staleCancel.StatusCode.ShouldBe(HttpStatusCode.PreconditionFailed);

        (await GetRemindersForItemAsync(client, listId, itemId)).Reminders.Single().Status.ShouldBe("pending");

        using var cancelled = await CancelAsync(client, created.Id, etagAfterReschedule);
        cancelled.StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await GetRemindersForItemAsync(client, listId, itemId)).Reminders.Single().Status.ShouldBe("cancelled");

        using var rescheduleAfterCancel = await RescheduleAsync(client, created.Id, newDueAt.AddDays(1));
        rescheduleAfterCancel.StatusCode.ShouldBe(HttpStatusCode.Conflict);

        var refusal = await ApiJson.ReadProblemAsync(rescheduleAfterCancel, TestToken);
        refusal.Code.ShouldBe("domain.invariantViolated", refusal.Body);
    }

    [Fact]
    public async Task AReminderGivenUp_ReadsFailed_AndCanBeNeitherCancelledNorRescheduled()
    {
        var (client, _, session) = await SignInAsync();
        var listId = await CreateTodoListAsync(client, "Chores");
        var itemId = await AddTodoItemAsync(client, listId, "Water the plants");
        var reminder = await ScheduleReminderAsync(client, listId, itemId, Clock.GetUtcNow().AddDays(1));

        await FailEveryAttemptAsync(session.UserId, reminder.Id);

        (await GetRemindersForItemAsync(client, listId, itemId)).Reminders.Single().Status.ShouldBe("failed");

        using var cancelled = await CancelAsync(client, reminder.Id);
        cancelled.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await ApiJson.ReadProblemAsync(cancelled, TestToken)).Code.ShouldBe("domain.invariantViolated");

        using var rescheduled = await RescheduleAsync(client, reminder.Id, Clock.GetUtcNow().AddDays(2));
        rescheduled.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await ApiJson.ReadProblemAsync(rescheduled, TestToken)).Code.ShouldBe("domain.invariantViolated");

        (await GetRemindersForItemAsync(client, listId, itemId)).Reminders.Single().Status.ShouldBe("failed");
    }

    [Fact]
    public async Task AnItemHoldingItsLimitOfPendingReminders_RefusesAnother_UntilOneIsCancelled()
    {
        var (client, _, _) = await SignInAsync();
        var listId = await CreateTodoListAsync(client, "Chores");
        var itemId = await AddTodoItemAsync(client, listId, "Water the plants");
        var dueAt = Clock.GetUtcNow().AddDays(1);

        var first = await ScheduleReminderAsync(client, listId, itemId, dueAt);

        for (int scheduled = 1; scheduled < Reminder.MaxPendingPerItem; scheduled++)
        {
            await ScheduleReminderAsync(client, listId, itemId, dueAt.AddMinutes(scheduled));
        }

        using var refused = await client.PostAsJsonAsync(
            $"{TodoListsRoute}/{listId}/items/{itemId}/reminders",
            new ScheduleReminderRequest(dueAt.AddHours(1)),
            TestToken);
        refused.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await ApiJson.ReadProblemAsync(refused, TestToken)).Code.ShouldBe("reminder.limitReached");

        using var cancelled = await CancelAsync(client, first.Id);
        cancelled.StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var accepted = await ScheduleReminderAsync(client, listId, itemId, dueAt.AddHours(1));
        accepted.Status.ShouldBe("pending", "only pending reminders count against the limit");
    }

    [Fact]
    public async Task SchedulingOnACompletedItem_IsRefusedWithTargetCompleted()
    {
        var (client, _, _) = await SignInAsync();
        var listId = await CreateTodoListAsync(client, "Chores");
        var itemId = await AddTodoItemAsync(client, listId, "Water the plants");
        await CompleteTodoItemWithoutRaisingAnEventAsync(itemId, Clock.GetUtcNow());

        using var refused = await client.PostAsJsonAsync(
            $"{TodoListsRoute}/{listId}/items/{itemId}/reminders",
            new ScheduleReminderRequest(Clock.GetUtcNow().AddDays(1)),
            TestToken);

        refused.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await ApiJson.ReadProblemAsync(refused, TestToken)).Code.ShouldBe("reminder.targetCompleted");
        (await GetRemindersForItemAsync(client, listId, itemId)).Reminders.ShouldBeEmpty();
    }

    [Fact]
    public async Task RemovingAnItem_ThenDeletingItsList_CancelsThePendingRemindersAtEachCommit()
    {
        var (client, _, _) = await SignInAsync();
        var listId = await CreateTodoListAsync(client, "Chores");
        var removedItemId = await AddTodoItemAsync(client, listId, "Water the plants");
        var keptItemId = await AddTodoItemAsync(client, listId, "Feed the cat");
        var dueAt = Clock.GetUtcNow().AddDays(1);
        await ScheduleReminderAsync(client, listId, removedItemId, dueAt);
        await ScheduleReminderAsync(client, listId, keptItemId, dueAt);

        using var removed = await client.DeleteAsync(
            new Uri($"{TodoListsRoute}/{listId}/items/{removedItemId}", UriKind.Relative),
            TestToken);
        removed.StatusCode.ShouldBe(HttpStatusCode.OK);

        (await GetRemindersForItemAsync(client, listId, removedItemId)).Reminders.Single().Status.ShouldBe("cancelled");
        (await GetRemindersForItemAsync(client, listId, keptItemId)).Reminders.Single().Status.ShouldBe(
            "pending",
            "removing one item leaves the reminders of the others alone");

        using var deleted = await client.DeleteAsync(new Uri($"{TodoListsRoute}/{listId}", UriKind.Relative), TestToken);
        deleted.StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await GetRemindersForItemAsync(client, listId, keptItemId)).Reminders.Single().Status.ShouldBe("cancelled");
    }

    [Fact]
    public async Task AReminder_AnswersNotModifiedToItsETag_AndStaysReadableOnceCancelled()
    {
        var (client, _, _) = await SignInAsync();
        var listId = await CreateTodoListAsync(client, "Chores");
        var itemId = await AddTodoItemAsync(client, listId, "Water the plants");
        var reminder = await ScheduleReminderAsync(client, listId, itemId, Clock.GetUtcNow().AddDays(1));
        var route = new Uri($"{RemindersRoute}/{reminder.Id}", UriKind.Relative);

        using var read = await client.GetAsync(route, TestToken);
        using var conditional = new HttpRequestMessage(HttpMethod.Get, route);
        conditional.Headers.IfNoneMatch.Add(read.Headers.ETag!);
        using var unchanged = await client.SendAsync(conditional, TestToken);
        unchanged.StatusCode.ShouldBe(HttpStatusCode.NotModified);

        using var cancelled = await CancelAsync(client, reminder.Id);
        cancelled.StatusCode.ShouldBe(HttpStatusCode.NoContent);

        using var afterCancel = await client.GetAsync(route, TestToken);
        afterCancel.StatusCode.ShouldBe(HttpStatusCode.OK, "cancelling keeps the reminder");
        (await ApiJson.ReadAsync<ReminderResponse>(afterCancel, TestToken)).Status.ShouldBe("cancelled");
    }

    [Fact]
    public async Task Scheduling_NeedsNoIfMatchBecauseNothingExistsYetToNameAVersionOf()
    {
        var (client, _, _) = await SignInAsync();
        var listId = await CreateTodoListAsync(client, "Chores");
        var itemId = await AddTodoItemAsync(client, listId, "Water the plants");

        var reminder = await ScheduleReminderAsync(client, listId, itemId, Clock.GetUtcNow().AddDays(1));

        reminder.Status.ShouldBe("pending");
    }

    [Fact]
    public async Task WithoutAnIfMatch_AnUnknownReminderIsStillAPlainNotFound()
    {
        var (client, _, _) = await SignInAsync();

        using var response = await CancelAsync(client, Guid.CreateVersion7());

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await ApiJson.ReadProblemAsync(response, TestToken)).Code.ShouldBe("reminder.notFound");
    }
}
