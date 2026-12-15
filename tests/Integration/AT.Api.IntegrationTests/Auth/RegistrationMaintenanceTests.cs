using System.Globalization;
using System.Net;
using AppTemplate.Api.Features.Maintenance.Contracts.Responses;
using AppTemplate.Api.IntegrationTests.Infrastructure;
using AppTemplate.Application.Core.Common.Events;
using AppTemplate.Infrastructure.Auth.Common.Contexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace AppTemplate.Api.IntegrationTests.Auth;

public sealed class RegistrationMaintenanceTests(ApiFixture fixture) : IntegrationTestBase(fixture)
{
    private const string _unconfirmedAccountsRoute = "/api/v1/maintenance/accounts/unconfirmed";

    [Fact]
    public async Task TheUnconfirmedAccountPurge_DeletesEachAsAnAdministratorsDeletionDoes_AndKeepsTheConfirmed()
    {
        var (adminClient, _, admin) = await SignInAsAdministratorAsync();
        var (_, _, confirmed) = await SignInAsync();
        Guid unconfirmed = await CreateUnconfirmedAccountAsync();
        Fixture.DomainEvents.Clear();

        var purge = await PurgeAsync(adminClient);

        purge.Deleted.ShouldBe(1);
        (await AccountExistsAsync(unconfirmed)).ShouldBeFalse();
        (await AccountExistsAsync(confirmed.UserId)).ShouldBeTrue();
        (await AccountExistsAsync(admin.UserId)).ShouldBeTrue();
        Fixture.DomainEvents.Of<UserAccountDeleted>()
            .Select(fact => fact.UserId.Value)
            .ShouldBe([unconfirmed]);
        (await CountAccountDeletedEventsAsync(unconfirmed)).ShouldBe(1);
    }

    [Fact]
    public async Task TheUnconfirmedAccountPurge_RunTwice_DeletesAndAnnouncesEachAccountOnce()
    {
        var (adminClient, _, _) = await SignInAsAdministratorAsync();
        Guid unconfirmed = await CreateUnconfirmedAccountAsync();
        Fixture.DomainEvents.Clear();

        (await PurgeAsync(adminClient)).Deleted.ShouldBe(1);
        (await PurgeAsync(adminClient)).Deleted.ShouldBe(0);

        Fixture.DomainEvents.Of<UserAccountDeleted>().Count.ShouldBe(1);
        (await CountAccountDeletedEventsAsync(unconfirmed)).ShouldBe(1);
    }

    [Fact]
    public async Task ThePendingRegistrationPurge_AnswersTheRowsItRemoved()
    {
        var (adminClient, _, _) = await SignInAsAdministratorAsync();

        using var response = await adminClient.DeleteAsync(
            new Uri("/api/v1/maintenance/pending-registrations/expired", UriKind.Relative), TestToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await ApiJson.ReadAsync<PurgeResponse>(response, TestToken)).Deleted.ShouldBe(0);
    }

    private static async Task<PurgeResponse> PurgeAsync(HttpClient adminClient)
    {
        using var response = await adminClient.DeleteAsync(new Uri(_unconfirmedAccountsRoute, UriKind.Relative), TestToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        return await ApiJson.ReadAsync<PurgeResponse>(response, TestToken);
    }

    private Task<Guid> CreateUnconfirmedAccountAsync() =>
        AccountTestSupport.SeedUnconfirmedAccountAsync(
            Fixture,
            string.Create(CultureInfo.InvariantCulture, $"unconfirmed-{Guid.NewGuid():N}@example.test"),
            ValidPassword,
            TestToken);

    private async Task<bool> AccountExistsAsync(Guid userId)
    {
        await using var scope = Fixture.Factory.Services.CreateAsyncScope();

        return await scope.ServiceProvider.GetRequiredService<AuthDbContext>().Users
            .AsNoTracking()
            .AnyAsync(user => user.Id == userId, TestToken);
    }

    private async Task<int> CountAccountDeletedEventsAsync(Guid userId) =>
        await Database.CountAsync(
            $"""
            SELECT count(*) FROM {DatabaseServer.Table(AuthDbContext.IdentitySchema, "SecurityEvents")}
            WHERE "UserId" = {DatabaseServer.Literal(userId)} AND "Kind" = 'AccountDeleted'
            """,
            TestToken);
}
