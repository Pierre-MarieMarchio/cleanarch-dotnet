using AppTemplate.Api.IntegrationTests.Infrastructure;
using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Domain.Core.Common.Primitives;
using AppTemplate.Domain.Features.Reminders.Model.Entities;
using AppTemplate.Domain.Features.Reminders.Repositories;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace AppTemplate.Api.IntegrationTests.Reminders;

public sealed class ReminderRepositoryTests(ApiFixture fixture) : IntegrationTestBase(fixture)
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

    private async Task<Guid> AStoredReminderAsync()
    {
        await using var scope = Fixture.Factory.Services.CreateAsyncScope();
        var now = Clock.GetUtcNow();
        var reminder = Reminder.Schedule(_owner, Guid.CreateVersion7(), Guid.CreateVersion7(), now.AddHours(1), now);

        scope.ServiceProvider.GetRequiredService<IReminderRepository>().Add(reminder);
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(TestToken);

        return reminder.Id;
    }
}
