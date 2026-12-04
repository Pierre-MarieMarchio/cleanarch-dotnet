using AppTemplate.Api.Common.Security;
using AppTemplate.Api.UnitTests.Composition;
using AppTemplate.Application;
using AppTemplate.Application.Core.Common.Events;
using AppTemplate.Application.Core.Common.Localization;
using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Application.Features.ExternalIdentity.Model.Dtos;
using AppTemplate.Application.Features.ExternalIdentity.Ports.ExternalIdentityStore;
using AppTemplate.Application.Features.ExternalIdentity.Services;
using AppTemplate.Domain.Core.Common.Events;
using AppTemplate.Domain.Core.Common.Primitives;
using AppTemplate.Infrastructure.Core.Common.Contexts;
using AppTemplate.Infrastructure.Persistence;
using AppTemplate.Infrastructure.Persistence.Common.Contexts;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Shouldly;
using Xunit;

namespace AppTemplate.Api.UnitTests.Features.ExternalIdentity;

public sealed class ExternalIdentityProvisioningTests : IAsyncLifetime
{
    private const string _issuer = "https://idp.example.com/realms/app";
    /*#if (tablePrefixes)
    private const string _identitiesTable = "\"external_identity_ExternalIdentities\"";
    private const string _rolesTable = "\"external_identity_RoleAssignments\"";
    #else*/
    private const string _identitiesTable = "\"ExternalIdentities\"";
    private const string _rolesTable = "\"RoleAssignments\"";
    /*#endif*/

    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero));
    private readonly RecordingPublisher _published = new();
    private readonly SwitchableLanguage _language = new();
    private string _database = null!;
    private SqliteConnection _keeper = null!;
    private ServiceProvider _services = null!;

    private static CancellationToken TestToken => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _database = SqliteSavingHost.AnInMemoryDatabase("external-identity");
        _keeper = new SqliteConnection(_database);
        await _keeper.OpenAsync(TestToken);

        _services = Compose();
        await SqliteSavingHost.CreateSchemaAsync<AppDbContext>(_services, _keeper, TestToken);
    }

    private ServiceProvider Compose()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>(StringComparer.Ordinal)
            {
                ["ConnectionStrings:Default"] = DatabaseProvider.DesignTimeConnectionString,
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IHttpContextAccessor>(new HttpContextAccessor());
        services.AddApiCallerIdentity();
        services.AddApplicationModule(configuration);
        services.AddPersistenceModule(configuration);
        services.AddSingleton<TimeProvider>(_clock);
        services.AddSingleton<IDomainEventPublisher>(_published);
        services.AddSingleton<ICurrentLanguage>(_language);
        SqliteSavingHost.OnSqlite<AppDbContext>(services, _database);

        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
    }

    public async ValueTask DisposeAsync()
    {
        await _services.DisposeAsync();
        await _keeper.DisposeAsync();
    }

    [Fact]
    public async Task AFirstRequest_CreatesOneMapping_ToANewOwner()
    {
        var owner = await ResolveAsync(Caller("subject-1", "a@example.com", "Ada"));

        var rows = await RowsAsync();
        rows.Count.ShouldBe(1);
        rows[0].UserId.ShouldBe(owner.Value);
        rows[0].Email.ShouldBe("a@example.com");
        rows[0].DisplayName.ShouldBe("Ada");
    }

    [Fact]
    public async Task TheSameCallerAgain_IsTheSameOwner_AndNoSecondRow()
    {
        var first = await ResolveAsync(Caller("subject-1"));
        var second = await ResolveAsync(Caller("subject-1"));

        second.ShouldBe(first);
        (await RowsAsync()).Count.ShouldBe(1);
    }

    [Fact]
    public async Task TwoSubjects_AreTwoOwners()
    {
        var first = await ResolveAsync(Caller("subject-1", "same@example.com"));
        var second = await ResolveAsync(Caller("subject-2", "same@example.com"));

        second.ShouldNotBe(first);
    }

    [Fact]
    public async Task TheSameSubjectFromAnotherIssuer_IsAnotherOwner()
    {
        var first = await ResolveAsync(Caller("subject-1"));
        var second = await ResolveAsync(Caller("subject-1") with { Issuer = "https://other.example.com" });

        second.ShouldNotBe(first);
    }

    [Fact]
    public async Task AChangedProfile_IsRefreshed_AndTheOwnerKept()
    {
        var owner = await ResolveAsync(Caller("subject-1", "old@example.com", "Old"));

        var again = await ResolveAsync(Caller("subject-1", "new@example.com", "New"));

        again.ShouldBe(owner);
        var row = (await RowsAsync()).Single();
        row.Email.ShouldBe("new@example.com");
        row.DisplayName.ShouldBe("New");
        row.UserId.ShouldBe(owner.Value);
    }

    [Fact]
    public async Task TheRequestsLanguage_IsKept_AndARequestInAnotherOneRefreshesIt()
    {
        _language.Tag = "fr-CA";
        await ResolveAsync(Caller("subject-1", "a@example.com"));
        (await RowsAsync()).Single().Language.ShouldBe("fr-CA");

        _clock.Advance(TimeSpan.FromMinutes(10));
        _language.Tag = "en";
        await ResolveAsync(Caller("subject-1", "a@example.com"));

        (await RowsAsync()).Single().Language.ShouldBe("en", "the account's language is that of its latest request, which background mails are written in.");
    }

    [Fact]
    public async Task AnUnchangedProfile_SeenAgainWithinTheGranularity_WritesNothing()
    {
        await ResolveAsync(Caller("subject-1", "a@example.com"));
        var firstSeen = (await RowsAsync()).Single().LastSeenAt;

        _clock.Advance(TimeSpan.FromMinutes(10));
        await ResolveAsync(Caller("subject-1", "a@example.com"));

        (await RowsAsync()).Single().LastSeenAt.ShouldBe(firstSeen);
    }

    [Fact]
    public async Task AnUnchangedProfile_SeenAfterTheGranularity_MovesLastSeen()
    {
        await ResolveAsync(Caller("subject-1", "a@example.com"));

        _clock.Advance(TimeSpan.FromHours(2));
        await ResolveAsync(Caller("subject-1", "a@example.com"));

        (await RowsAsync()).Single().LastSeenAt.ShouldBe(_clock.GetUtcNow());
    }

    [Fact]
    public async Task AnOversizedAddress_IsNotKept_AndAnOversizedNameIsShortened()
    {
        await ResolveAsync(Caller("subject-1", new string('a', 400) + "@example.com", new string('n', 300)));

        var row = (await RowsAsync()).Single();
        row.Email.ShouldBeNull();
        row.DisplayName!.Length.ShouldBe(256);
    }

    [Fact]
    public async Task ConcurrentFirstRequests_AllAnswerOneOwner()
    {
        var owners = await Task.WhenAll(Enumerable.Range(0, 8).Select(async _ =>
        {
            try
            {
                return await ResolveAsync(Caller("subject-1"));
            }
            catch (DbUpdateException)
            {
                return null;
            }
        }));

        owners.Where(owner => owner is not null).Distinct().Count().ShouldBe(1);
        (await RowsAsync()).Count.ShouldBe(1);
    }

    [Fact]
    public async Task LocalRoles_AreReadForTheOwner_InOrdinalOrder()
    {
        var owner = await ResolveAsync(Caller("subject-1"));
        await ExecuteAsync(
            $"INSERT INTO {_rolesTable} (\"UserId\", \"Role\") VALUES ('{owner.Value.ToString().ToUpperInvariant()}', 'Reader'), ('{owner.Value.ToString().ToUpperInvariant()}', 'Admin')");

        await using var scope = _services.CreateAsyncScope();
        var roles = await scope.ServiceProvider.GetRequiredService<IExternalIdentityService>()
            .ListAssignedRolesAsync(owner, TestToken);

        roles.ShouldBe(["Admin", "Reader"]);
    }

    [Fact]
    public async Task TheProfile_IsTheMostRecentlySeenMappingOfTheOwner()
    {
        var owner = await ResolveAsync(Caller("old-subject", "old@example.com", "Old"));

        _clock.Advance(TimeSpan.FromDays(1));
        await using (var scope = _services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<IExternalIdentityStore>().TryAddAsync(
                new ExternalIdentityLink("https://new.example.com", "new-subject", owner, "new@example.com", "New", "en", _clock.GetUtcNow()),
                TestToken);
        }

        await using var read = _services.CreateAsyncScope();
        var profile = await read.ServiceProvider.GetRequiredService<IExternalIdentityService>()
            .FindProfileAsync(owner, TestToken);

        profile.ShouldNotBeNull();
        profile.Email.ShouldBe("new@example.com");
        (await ResolveAsync(new ExternalCallerDto("https://new.example.com", "new-subject", null, null))).ShouldBe(owner);
    }

    [Fact]
    public async Task ADeletedOwner_LosesItsMappingsAndRoles_AndIsPublished()
    {
        var owner = await ResolveAsync(Caller("subject-1", "a@example.com", "Ada"));
        await ExecuteAsync(
            $"INSERT INTO {_rolesTable} (\"UserId\", \"Role\") VALUES ('{owner.Value.ToString().ToUpperInvariant()}', 'Admin')");

        await using var scope = _services.CreateAsyncScope();
        var deletion = await scope.ServiceProvider.GetRequiredService<IExternalIdentityService>()
            .DeleteAsync(owner, TestToken);

        deletion.IsSuccess.ShouldBeTrue();
        (await RowsAsync()).ShouldBeEmpty();

        await using var read = _services.CreateAsyncScope();
        (await read.ServiceProvider.GetRequiredService<IExternalIdentityService>()
            .ListAssignedRolesAsync(owner, TestToken)).ShouldBeEmpty();

        var fact = _published.Events.OfType<UserAccountDeleted>().Single();
        fact.UserId.ShouldBe(owner);
        fact.OccurredAt.ShouldBe(_clock.GetUtcNow());
    }

    [Fact]
    public async Task ASecondDeletionOfTheSameOwner_IsNotFound()
    {
        var owner = await ResolveAsync(Caller("subject-1"));

        await using (var first = _services.CreateAsyncScope())
        {
            (await first.ServiceProvider.GetRequiredService<IExternalIdentityService>()
                .DeleteAsync(owner, TestToken)).IsSuccess.ShouldBeTrue();
        }

        await using var second = _services.CreateAsyncScope();
        var again = await second.ServiceProvider.GetRequiredService<IExternalIdentityService>()
            .DeleteAsync(owner, TestToken);

        again.IsFailure.ShouldBeTrue();
        again.Error!.Code.ShouldBe("externalIdentity.mapping.notFound");
        _published.Events.OfType<UserAccountDeleted>().ShouldHaveSingleItem();
    }

    [Fact]
    public async Task AnOwnerNoMappingNames_IsNotFoundAndPublishesNothing()
    {
        var unknown = UserId.Create(Guid.CreateVersion7());

        await using var scope = _services.CreateAsyncScope();
        var deletion = await scope.ServiceProvider.GetRequiredService<IExternalIdentityService>()
            .DeleteAsync(unknown, TestToken);

        deletion.IsFailure.ShouldBeTrue();
        deletion.Error!.Code.ShouldBe("externalIdentity.mapping.notFound");
        _published.Events.ShouldBeEmpty();
    }

    private static ExternalCallerDto Caller(string subject, string? email = null, string? name = null) =>
        new(_issuer, subject, email, name);

    private async Task<UserId> ResolveAsync(ExternalCallerDto caller)
    {
        await using var scope = _services.CreateAsyncScope();

        return await scope.ServiceProvider.GetRequiredService<IExternalIdentityService>().ResolveAsync(caller, TestToken);
    }

    private async Task<List<Row>> RowsAsync()
    {
        await using var command = _keeper.CreateCommand();
        command.CommandText =
            $"SELECT \"UserId\", \"Email\", \"DisplayName\", \"LastSeenAt\", \"Language\" FROM {_identitiesTable}";

        await using var reader = await command.ExecuteReaderAsync(TestToken);
        List<Row> rows = [];

        while (await reader.ReadAsync(TestToken))
        {
            rows.Add(new Row(
                reader.GetGuid(0),
                await reader.IsDBNullAsync(1, TestToken) ? null : reader.GetString(1),
                await reader.IsDBNullAsync(2, TestToken) ? null : reader.GetString(2),
                LastSeenAtOf(reader),
                await reader.IsDBNullAsync(4, TestToken) ? null : reader.GetString(4)));
        }

        return rows;
    }

    private static DateTimeOffset LastSeenAtOf(SqliteDataReader reader)
    {
        /*#if (sqlite)
        return (DateTimeOffset)new Microsoft.EntityFrameworkCore.Storage.ValueConversion.DateTimeOffsetToBinaryConverter().ConvertFromProvider(reader.GetInt64(3))!;
        #else*/
        return reader.GetFieldValue<DateTimeOffset>(3);
        /*#endif*/
    }

    private async Task ExecuteAsync(string sql)
    {
        await using var command = _keeper.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(TestToken);
    }

    private sealed record Row(Guid UserId, string? Email, string? DisplayName, DateTimeOffset LastSeenAt, string? Language);

    private sealed class SwitchableLanguage : ICurrentLanguage
    {
        public string Tag { get; set; } = "en";
    }

    private sealed class RecordingPublisher : IDomainEventPublisher
    {
        private readonly List<IDomainEvent> _events = [];

        public IReadOnlyList<IDomainEvent> Events
        {
            get
            {
                lock (_events)
                {
                    return [.. _events];
                }
            }
        }

        public Task PublishAsync(IDomainEvent domainEvent, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(domainEvent);

            lock (_events)
            {
                _events.Add(domainEvent);
            }

            return Task.CompletedTask;
        }
    }
}
