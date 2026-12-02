using AppTemplate.Api.IntegrationTests.Infrastructure;
using AppTemplate.Application.Features.Files.Ports.OwnerQuotaLock;
using AppTemplate.Domain.Core.Common.Primitives;
using AppTemplate.Domain.Features.Files.Model.ValueObjects;
using AppTemplate.Infrastructure.Persistence.Common.Contexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace AppTemplate.Api.IntegrationTests.Files;

public sealed class OwnerQuotaLockWaitLimitTests(ApiFixture fixture) : IntegrationTestBase(fixture)
{
    [Fact]
    public async Task TheWaitLimit_EndsWithTheTransaction_OnTheConnectionThatTookTheLock()
    {
        await using var scope = Fixture.Factory.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<AppDbContext>().Database;

        await database.OpenConnectionAsync(TestToken);
        string before = await LockTimeoutAsync(database);

        await scope.ServiceProvider.GetRequiredService<IOwnerQuotaLock>().RunExclusivelyAsync(
            UserId.Create(Guid.CreateVersion7()),
            FileCategory.Create("document"),
            _ => Task.FromResult(0),
            TestToken);

        (await LockTimeoutAsync(database)).ShouldBe(before, "the connection goes on serving queries after the lock's transaction.");
    }

    private static Task<string> LockTimeoutAsync(DatabaseFacade database) =>
        database.SqlQuery<string>($"SELECT current_setting('lock_timeout') AS \"Value\"").SingleAsync(TestToken);
}
