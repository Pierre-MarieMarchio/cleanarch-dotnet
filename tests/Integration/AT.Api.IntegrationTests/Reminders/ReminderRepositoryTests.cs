using AppTemplate.Api.IntegrationTests.Infrastructure;
using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Domain.Core.Common.Primitives;
using AppTemplate.Domain.Features.Reminders.Model.Entities;
using AppTemplate.Domain.Features.Reminders.Repositories;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace AppTemplate.Api.IntegrationTests.Reminders;

public sealed class ReminderRepositoryTests(ApiFixture fixture) : RemindersTestBase(fixture)
{
    private static readonly UserId _owner = UserId.Create(Guid.CreateVersion7());

    [Fact]
    public async Task ARemovedReminder_StaysRemovedForTheRestOfTheScope()
    {
        var reminderId = await AStoredReminderAsync();

        await using var scope = Fixture.Factory.Services.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IReminderRepository>();

        var reminder = await repository.GetAsync(_owner, reminderId, TestToken);
        repository.Remove(reminder.ShouldNotBeNull());

        (await repository.GetAsync(_owner, reminderId, TestToken)).ShouldBeNull(
            "the scope removed it: reloading the row it has not deleted yet would hand back a live reminder");
    }

    [Fact]
    public async Task AListRead_OmitsAReminderTheScopeRemoved()
    {
        var reminderId = await AStoredReminderAsync();

        await using var scope = Fixture.Factory.Services.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IReminderRepository>();

        repository.Remove((await repository.GetAsync(_owner, reminderId, TestToken)).ShouldNotBeNull());

        (await repository.GetForOwnerAsync(_owner, TestToken)).ShouldNotContain(
            reminder => reminder.Id == reminderId,
            "the scope removed it: the row it has not deleted yet must not come back through a list");
    }

    [Fact]
    public async Task AReminderGivenUp_IsNoLongerDue()
    {
        var reminderId = await AStoredReminderAsync();
        await FailEveryAttemptAsync(_owner.Value, reminderId);

        await using var scope = Fixture.Factory.Services.CreateAsyncScope();
        var due = await scope.ServiceProvider.GetRequiredService<IReminderRepository>()
            .GetDueAsync(Clock.GetUtcNow().AddDays(1), batchSize: 10_000, TestToken);

        due.ShouldNotContain(
            reminder => reminder.Id == reminderId,
            "a reminder given up after its last allowed attempt must never take a place in a pass again");
    }

    [Fact]
    public async Task AnItemsReminders_AreReadForOneOwnerOnly()
    {
        var todoItemId = Guid.CreateVersion7();
        var mine = await AStoredReminderAsync(_owner, todoItemId);
        await AStoredReminderAsync(UserId.Create(Guid.CreateVersion7()), todoItemId);

        await using var scope = Fixture.Factory.Services.CreateAsyncScope();
        var read = await scope.ServiceProvider.GetRequiredService<IReminderRepository>()
            .GetForTodoItemAsync(_owner, todoItemId, TestToken);

        read.Select(reminder => reminder.Id).ShouldBe(
            [mine],
            "another owner's reminder on the same item id belongs to another owner's data");
    }

    [Fact]
    public async Task SeveralItemsReminders_AreReadForOneOwnerOnly()
    {
        Guid[] todoItemIds = [Guid.CreateVersion7(), Guid.CreateVersion7()];
        var first = await AStoredReminderAsync(_owner, todoItemIds[0]);
        var second = await AStoredReminderAsync(_owner, todoItemIds[1]);
        await AStoredReminderAsync(UserId.Create(Guid.CreateVersion7()), todoItemIds[1]);
        await AStoredReminderAsync(_owner, Guid.CreateVersion7());

        await using var scope = Fixture.Factory.Services.CreateAsyncScope();
        var read = await scope.ServiceProvider.GetRequiredService<IReminderRepository>()
            .GetForTodoItemsAsync(_owner, todoItemIds, TestToken);

        read.Select(reminder => reminder.Id).ShouldBe(
            [first, second],
            ignoreOrder: true,
            "the read keeps the owner's reminders on the items named, and nobody else's");
    }

    private Task<Guid> AStoredReminderAsync() => AStoredReminderAsync(_owner, Guid.CreateVersion7());

    private async Task<Guid> AStoredReminderAsync(UserId owner, Guid todoItemId)
    {
        await using var scope = Fixture.Factory.Services.CreateAsyncScope();
        var now = Clock.GetUtcNow();
        var reminder = Reminder.Schedule(owner, Guid.CreateVersion7(), todoItemId, now.AddHours(1), now);

        scope.ServiceProvider.GetRequiredService<IReminderRepository>().Add(reminder);
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(TestToken);

        return reminder.Id;
    }
}
