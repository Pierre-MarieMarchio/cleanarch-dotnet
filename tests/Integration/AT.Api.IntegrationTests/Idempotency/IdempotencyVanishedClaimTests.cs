using System.Data.Common;
using AppTemplate.Api.IntegrationTests.Infrastructure;
using AppTemplate.Application.Core.Common.Idempotency;
using AppTemplate.Infrastructure.Persistence.Common.Contexts;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Shouldly;
using Xunit;

namespace AppTemplate.Api.IntegrationTests.Idempotency;

public sealed class IdempotencyVanishedClaimTests(ApiFixture fixture) : IntegrationTestBase(fixture)
{
    [Fact]
    public async Task AClaimReleasedBetweenTheFailedInsertAndTheRead_IsClaimedByTheRetry()
    {
        var race = new ClaimRace();
        await using var host = HostWith(race);
        await using var scope = host.Services.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<IIdempotencyStore>();
        var clock = host.Services.GetRequiredService<FakeTimeProvider>();
        var key = AKey("released-meanwhile");
        await ClaimAsync(store, clock, key);

        race.AfterAFailedSave = ct => store.ReleaseAsync(key, ct);

        (await ClaimAsync(store, clock, key)).Status.ShouldBe(
            IdempotencyStatus.Claimed,
            "the first attempt failed and released its claim; the retry runs instead of answering 500");
        race.AfterAFailedSave.ShouldBeNull("the claim must have vanished between the failed insert and the read");
    }

    [Fact]
    public async Task AClaimTakenAgainBeforeTheSecondInsert_AnswersInProgress()
    {
        var race = new ClaimRace();
        await using var host = HostWith(race);
        await using var scope = host.Services.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<IIdempotencyStore>();
        var clock = host.Services.GetRequiredService<FakeTimeProvider>();
        var key = AKey("taken-again");
        await ClaimAsync(store, clock, key);

        race.AfterAFailedSave = async ct =>
        {
            await store.ReleaseAsync(key, ct);
            race.BeforeTheNextSave = async nextCt => await ClaimAsync(store, clock, key, nextCt);
        };

        (await ClaimAsync(store, clock, key)).Status.ShouldBe(
            IdempotencyStatus.InProgress,
            "one retry closes the window; a second miss is a real conflict");
        race.BeforeTheNextSave.ShouldBeNull("a rival must have claimed the key before the second insert");
    }

    [Fact]
    public async Task AnAbandonedClaimReleasedBeforeItsReclaim_IsClaimedByTheRetry()
    {
        var race = new ClaimRace();
        await using var host = HostWith(race);
        await using var scope = host.Services.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<IIdempotencyStore>();
        var clock = host.Services.GetRequiredService<FakeTimeProvider>();
        var key = AKey("released-before-reclaim");
        await ClaimAsync(store, clock, key);
        clock.Advance(TimeSpan.FromMinutes(16));

        race.BeforeTheReclaim = ct => store.ReleaseAsync(key, ct);

        (await ClaimAsync(store, clock, key)).Status.ShouldBe(
            IdempotencyStatus.Claimed,
            "the abandoned claim vanished before the reclaim could take it; the retry runs");
        race.BeforeTheReclaim.ShouldBeNull("the claim must have vanished just before the reclaim's UPDATE");
    }

    private WebApplicationFactory<Program> HostWith(ClaimRace race) =>
        Fixture.Factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(
            services => services.ConfigureDbContext<AppDbContext>(options => options.AddInterceptors(race))));

    private static Task<IdempotencyClaim> ClaimAsync(
        IIdempotencyStore store,
        FakeTimeProvider clock,
        IdempotencyKey key,
        CancellationToken? ct = null)
    {
        var now = clock.GetUtcNow();

        return store.ClaimAsync(key, now.AddHours(24), now.AddMinutes(15), ct ?? TestToken);
    }

    private static IdempotencyKey AKey(string key) =>
        IdempotencyKey.Create(
            userId: Guid.NewGuid(),
            key: key,
            endpoint: "POST /api/v1/things",
            fingerprint: new string('a', 64),
            maxKeyLength: 512).Value;

    private sealed class ClaimRace : DbCommandInterceptor, ISaveChangesInterceptor
    {
        public Func<CancellationToken, Task>? AfterAFailedSave { get; set; }

        public Func<CancellationToken, Task>? BeforeTheNextSave { get; set; }

        public Func<CancellationToken, Task>? BeforeTheReclaim { get; set; }

        public async Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default) =>
            await RunOnceAsync(() => AfterAFailedSave, () => AfterAFailedSave = null, cancellationToken);

        public async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            await RunOnceAsync(() => BeforeTheNextSave, () => BeforeTheNextSave = null, cancellationToken);
            return result;
        }

        public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("UPDATE", StringComparison.OrdinalIgnoreCase)
                && command.CommandText.Contains("IdempotencyKeys", StringComparison.Ordinal))
            {
                await RunOnceAsync(() => BeforeTheReclaim, () => BeforeTheReclaim = null, cancellationToken);
            }

            return result;
        }

        private static async Task RunOnceAsync(
            Func<Func<CancellationToken, Task>?> read,
            Action disarm,
            CancellationToken cancellationToken)
        {
            if (read() is not { } action)
            {
                return;
            }

            disarm();
            await action(cancellationToken);
        }
    }
}
