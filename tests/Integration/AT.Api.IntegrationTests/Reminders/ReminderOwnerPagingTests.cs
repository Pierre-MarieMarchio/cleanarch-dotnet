using AppTemplate.Api.IntegrationTests.Infrastructure;
using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Application.Features.Reminders.Ports.ReminderQueries;
using AppTemplate.Domain.Core.Common.Primitives;
using AppTemplate.Domain.Features.Reminders.Model.Entities;
using AppTemplate.Domain.Features.Reminders.Repositories;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace AppTemplate.Api.IntegrationTests.Reminders;

public sealed class ReminderOwnerPagingTests(ApiFixture fixture) : RemindersTestBase(fixture)
{
    private const int _pageSize = 2;

    [Fact]
    public async Task OwnersReadPageByPage_ComeOnceEach_WhateverOrderTheDatabaseKeepsIdsIn()
    {
        UserId[] owners = [.. Enumerable.Range(1, 5).Select(OrderedApartByEachDatabase)];
        await StoreRemindersForAsync([owners[0], .. owners]);

        var read = await EveryPageAsync();

        read.ShouldBeUnique("a page starts after the last id of the one before, so no owner comes twice");
        owners.ShouldAllBe(owner => read.Contains(owner), "no owner falls between two pages");
    }

    private static UserId OrderedApartByEachDatabase(int rank) =>
        UserId.Create(new Guid($"{rank:x8}-0000-4000-8000-{10 - rank:x12}"));

    private async Task StoreRemindersForAsync(IEnumerable<UserId> owners)
    {
        await using var scope = Fixture.Factory.Services.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IReminderRepository>();
        var now = Clock.GetUtcNow();

        foreach (var owner in owners)
        {
            repository.Add(Reminder.Schedule(owner, Guid.CreateVersion7(), Guid.CreateVersion7(), now.AddHours(1), now));
        }

        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(TestToken);
    }

    private async Task<List<UserId>> EveryPageAsync()
    {
        await using var scope = Fixture.Factory.Services.CreateAsyncScope();
        var queries = scope.ServiceProvider.GetRequiredService<IReminderQueries>();
        List<UserId> read = [];
        IReadOnlyList<UserId> page;

        do
        {
            page = await queries.ListDataOwnerIdsAsync(read.Count == 0 ? null : read[^1], _pageSize, TestToken);
            read.AddRange(page);
        }
        while (page.Count == _pageSize);

        return read;
    }
}
