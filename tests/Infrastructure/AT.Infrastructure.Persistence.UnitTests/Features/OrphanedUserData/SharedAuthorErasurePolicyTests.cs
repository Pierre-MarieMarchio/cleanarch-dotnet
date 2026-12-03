using AppTemplate.Application.Core.Common.Concurrency;
using AppTemplate.Domain.Core.Common.Primitives;
using AppTemplate.Infrastructure.Core;
using AppTemplate.Infrastructure.Persistence.Features.OrphanedUserData.Adapters.Policies;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace AppTemplate.Infrastructure.Persistence.UnitTests.Features.OrphanedUserData;

public sealed class SharedAuthorErasurePolicyTests : IAsyncLifetime
{
    private const int _batch = SharedAuthorErasurePolicy<ProbeContext>.RowsPerSave;

    private static readonly Guid _gone = new("10000000-0000-0000-0000-000000000001");

    private static readonly Guid _kept = new("20000000-0000-0000-0000-000000000002");

    private static readonly Guid _hiddenAuthor = new("30000000-0000-0000-0000-000000000003");

    private static readonly Guid _owner = new("40000000-0000-0000-0000-000000000004");

    private readonly string _database = new SqliteConnectionStringBuilder
    {
        DataSource = $"erasure-{Guid.NewGuid():N}",
        Mode = SqliteOpenMode.Memory,
        Cache = SqliteCacheMode.Shared,
    }.ToString();

    private readonly SqliteConnection _keeper;

    private readonly ProbeSaves _saves = new();

    public SharedAuthorErasurePolicyTests() => _keeper = new SqliteConnection(_database);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await _keeper.OpenAsync(Token);

        await using var context = ProbeContext.On(_database);
        await context.Database.EnsureCreatedAsync(Token);
        await context.Database.ExecuteSqlRawAsync(ProbeContext.RaiseVersionTrigger, Token);
    }

    public async ValueTask DisposeAsync() => await _keeper.DisposeAsync();

    [Fact]
    public async Task TheOwnerList_NamesEveryAuthorOfASharedRow_HiddenOnesIncluded_AndNoOwnedOrKeylessOne()
    {
        await SeedAsync(
            new SharedProbe { CreatedBy = _gone, LastModifiedBy = _kept },
            new SharedProbe { CreatedBy = _hiddenAuthor, IsArchived = true },
            new OwnedProbe { OwnerId = _owner, CreatedBy = _owner });

        await using var scope = Services().CreateAsyncScope();
        var owners = await Policy(scope).ListDataOwnerIdsAsync(null, 10, Token);

        owners.Select(owner => owner.Value).ShouldBe([_gone, _kept, _hiddenAuthor]);
    }

    [Fact]
    public async Task ErasingAnAuthor_ClearsEachColumnThatNamesThem_RaisesTheVersion_AndLeavesEveryOtherAuthor()
    {
        var created = new SharedProbe { CreatedBy = _gone, LastModifiedBy = _kept };
        var modified = new SharedProbe { CreatedBy = _kept, LastModifiedBy = _gone };
        var other = new SharedProbe { CreatedBy = _kept };
        var hidden = new SharedProbe { CreatedBy = _gone, IsArchived = true };
        var owned = new OwnedProbe { OwnerId = _owner, CreatedBy = _gone };
        await SeedAsync(created, modified, other, hidden, owned);

        bool erased = await ApplyAsync(_gone);

        erased.ShouldBeTrue();
        await using var context = ProbeContext.On(_database);
        var rows = await context.Shared.IgnoreQueryFilters().AsNoTracking().ToDictionaryAsync(row => row.Id, Token);
        (rows[created.Id].CreatedBy, rows[created.Id].LastModifiedBy).ShouldBe((null, _kept));
        (rows[modified.Id].CreatedBy, rows[modified.Id].LastModifiedBy).ShouldBe((_kept, null));
        rows[hidden.Id].CreatedBy.ShouldBeNull("a row its query filter hides still names the account");
        rows[created.Id].Version.ShouldBeGreaterThan(1u, "a caller holding the version loaded before must be refused");
        rows[other.Id].Version.ShouldBe(1u, "a row that names no deleted account is not written");
        (await context.Owned.AsNoTracking().SingleAsync(Token)).CreatedBy.ShouldBe(_gone, "an owned row is its owner's policy's to erase");
    }

    [Fact]
    public async Task ManyRows_AreErasedABoundedNumberPerSave_UntilNoneNamesTheAccount()
    {
        await SeedAsync([.. Enumerable.Range(0, _batch + 1).Select(_ => new SharedProbe { CreatedBy = _gone })]);

        bool erased = await ApplyAsync(_gone);

        erased.ShouldBeTrue();
        _saves.Written.ShouldBe([_batch, 1]);
        (await RowsNamingAsync(_gone)).ShouldBe(0);
    }

    [Fact]
    public async Task AnEditMadeWhileTheRowsAreErased_IsAConflict_AndTheSavesBeforeItStay()
    {
        await SeedAsync([.. Enumerable.Range(0, _batch + 1).Select(_ => new SharedProbe { CreatedBy = _gone })]);
        _saves.BeforeSave(2, () => EditEveryRowAsync());

        await Should.ThrowAsync<ConcurrencyConflictException>(async () => await ApplyAsync(_gone));

        _saves.Written.ShouldBe([_batch], "the erasure stops at the conflict and the next pass retries it");
        (await RowsNamingAsync(_gone)).ShouldBe(1);
    }

    [Fact]
    public async Task AnAccountNoRowNames_WritesNothing()
    {
        await SeedAsync(new SharedProbe { CreatedBy = _kept });

        bool erased = await ApplyAsync(_gone);

        erased.ShouldBeFalse();
        _saves.Written.ShouldBeEmpty();
    }

    private ServiceProvider Services()
    {
        var services = new ServiceCollection();
        services.AddDbContext<ProbeContext>(options => options.UseSqlite(_database).AddInterceptors(_saves));
        services.AddContextUnitOfWork<ProbeContext>();
        services.AddScoped<SharedAuthorErasurePolicy<ProbeContext>>();

        return services.BuildServiceProvider();
    }

    private static SharedAuthorErasurePolicy<ProbeContext> Policy(AsyncServiceScope scope) =>
        scope.ServiceProvider.GetRequiredService<SharedAuthorErasurePolicy<ProbeContext>>();

    private async Task<bool> ApplyAsync(Guid author)
    {
        await using var provider = Services();
        await using var scope = provider.CreateAsyncScope();

        return await Policy(scope).ApplyAsync(UserId.Create(author), Token);
    }

    private async Task SeedAsync(params object[] rows)
    {
        await using var context = ProbeContext.On(_database);
        context.AddRange(rows);
        await context.SaveChangesAsync(Token);
    }

    private async Task<int> RowsNamingAsync(Guid author)
    {
        await using var context = ProbeContext.On(_database);

        return await context.Shared.CountAsync(row => row.CreatedBy == author || row.LastModifiedBy == author, Token);
    }

    private async Task EditEveryRowAsync()
    {
        await using var editor = new SqliteConnection(_database);
        await editor.OpenAsync(Token);
        await using var command = editor.CreateCommand();
        command.CommandText = """UPDATE "SharedProbes" SET "Name" = 'edited'""";
        await command.ExecuteNonQueryAsync(Token);
    }
}
