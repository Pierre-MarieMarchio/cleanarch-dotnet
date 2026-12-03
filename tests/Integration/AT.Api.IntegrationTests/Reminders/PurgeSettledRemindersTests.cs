using AppTemplate.Api.IntegrationTests.Infrastructure;
using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Application.Features.Reminders.Ports.SettledReminderStore;
using AppTemplate.Application.Features.Reminders.UseCases.Commands.PurgeSettledReminders;
using AppTemplate.Domain.Core.Common.Primitives;
using AppTemplate.Domain.Features.Reminders.Model.Entities;
using AppTemplate.Domain.Features.Reminders.Model.ValueObjects;
using AppTemplate.Domain.Features.Reminders.Repositories;
using Mediator;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace AppTemplate.Api.IntegrationTests.Reminders;

public sealed class PurgeSettledRemindersTests(ApiFixture fixture) : RemindersTestBase(fixture)
{
    private static readonly UserId _owner = UserId.Create(Guid.CreateVersion7());

    [Fact]
    public async Task ThePurge_RemovesSettledRemindersPastTheRetention_AndKeepsTheYoungerOnes()
    {
        var past = Clock.GetUtcNow().AddDays(-31);
        Guid[] old =
        [
            await AReminderAsync(ReminderState.Fired, past),
            await AReminderAsync(ReminderState.Cancelled, past),
            await AReminderAsync(ReminderState.Failed, past),
        ];
        var young = await AReminderAsync(ReminderState.Fired, Clock.GetUtcNow().AddDays(-29));

        int purged = await PurgeAsync();

        purged.ShouldBe(3);
        (await StoredAsync([.. old, young])).ShouldBe(
            [young],
            "the default retention is 30 days: a settled reminder due 31 days ago goes, one due 29 days ago stays");
    }

    [Fact]
    public async Task ThePurge_NeverRemovesAPendingReminder()
    {
        var pending = await AReminderAsync(ReminderState.Pending, Clock.GetUtcNow().AddDays(-365));

        await PurgeAsync();

        (await StoredAsync([pending])).ShouldBe(
            [pending],
            "a pending reminder still has a mail to send, however long ago it fell due");
    }

    [Fact]
    public async Task ABatch_RemovesNoMoreThanItsSize_WithinAStatusAndAcrossThem()
    {
        var past = Clock.GetUtcNow().AddDays(-60);
        Guid[] settled =
        [
            await AReminderAsync(ReminderState.Fired, past),
            await AReminderAsync(ReminderState.Fired, past),
            await AReminderAsync(ReminderState.Fired, past),
            await AReminderAsync(ReminderState.Cancelled, past),
            await AReminderAsync(ReminderState.Cancelled, past),
            await AReminderAsync(ReminderState.Failed, past),
        ];

        await using var scope = Fixture.Factory.Services.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<ISettledReminderStore>();

        (await store.PurgeBatchAsync(Clock.GetUtcNow(), batchSize: 2, TestToken)).ShouldBe(2);
        (await StoredAsync(settled)).Count.ShouldBe(4, "a batch of two takes two of the three fired reminders, no more");
        (await store.PurgeBatchAsync(Clock.GetUtcNow(), batchSize: 2, TestToken)).ShouldBe(2);
        (await StoredAsync(settled)).Count.ShouldBe(
            2,
            "the last fired reminder leaves room for one of the two cancelled ones, no more");
        (await store.PurgeBatchAsync(Clock.GetUtcNow(), batchSize: 2, TestToken)).ShouldBe(2);
        (await StoredAsync(settled)).ShouldBeEmpty();
    }

    private async Task<Guid> AReminderAsync(ReminderState state, DateTimeOffset dueAt)
    {
        var reminderId = await AStoredReminderAsync();

        await SettleAsync(reminderId, state);
        await BackdateReminderAsync(reminderId, dueAt);

        return reminderId;
    }

    private async Task<Guid> AStoredReminderAsync()
    {
        await using var scope = Fixture.Factory.Services.CreateAsyncScope();
        var now = Clock.GetUtcNow();
        var reminder = Reminder.Schedule(_owner, Guid.CreateVersion7(), Guid.CreateVersion7(), now.AddHours(1), now);

        scope.ServiceProvider.GetRequiredService<IReminderRepository>().Add(reminder);
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(TestToken);

        return reminder.Id;
    }

    private async Task SettleAsync(Guid reminderId, ReminderState state)
    {
        if (state == ReminderState.Failed)
        {
            await FailEveryAttemptAsync(_owner.Value, reminderId);

            return;
        }

        await using var scope = Fixture.Factory.Services.CreateAsyncScope();
        var reminder = (await scope.ServiceProvider.GetRequiredService<IReminderRepository>()
            .GetAsync(_owner, reminderId, TestToken)).ShouldNotBeNull();

        if (state == ReminderState.Fired)
        {
            reminder.MarkNotified(Clock.GetUtcNow());
        }
        else if (state == ReminderState.Cancelled)
        {
            reminder.Cancel();
        }

        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(TestToken);
    }

    private async Task<int> PurgeAsync()
    {
        await using var scope = Fixture.Factory.Services.CreateAsyncScope();

        return (await scope.ServiceProvider.GetRequiredService<ISender>()
            .Send(new PurgeSettledRemindersCommand(), TestToken)).Value;
    }

    private async Task<List<Guid>> StoredAsync(Guid[] reminderIds)
    {
        var stored = new List<Guid>();

        foreach (var reminderId in reminderIds)
        {
            await using var scope = Fixture.Factory.Services.CreateAsyncScope();
            var reminder = await scope.ServiceProvider.GetRequiredService<IReminderRepository>()
                .GetAsync(_owner, reminderId, TestToken);

            if (reminder is not null)
            {
                stored.Add(reminderId);
            }
        }

        return stored;
    }
}
