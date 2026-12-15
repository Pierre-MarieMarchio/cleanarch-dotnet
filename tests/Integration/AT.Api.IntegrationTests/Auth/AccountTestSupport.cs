using AppTemplate.Api.IntegrationTests.Infrastructure;
using AppTemplate.Application.Auth.Features.Accounts.Ports.AccountAdministration;
using AppTemplate.Infrastructure.Auth.Common.Contexts;
using AppTemplate.Infrastructure.Auth.Common.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AppTemplate.Api.IntegrationTests.Auth;

internal static class AccountTestSupport
{
    public static async Task<AppUser?> FindAsync(ApiFixture fixture, string email, CancellationToken cancellationToken)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();

        return await scope.ServiceProvider.GetRequiredService<AuthDbContext>().Users
            .AsNoTracking()
            .SingleOrDefaultAsync(row => row.Email == email, cancellationToken);
    }

    public static async Task<Guid> SeedUnconfirmedAccountAsync(
        ApiFixture fixture,
        string email,
        string password,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var user = new AppUser
        {
            UserName = email,
            Email = email,
            EmailConfirmed = false,
            CreatedAt = fixture.Clock.GetUtcNow(),
        };

        var created = await userManager.CreateAsync(user, password);

        created.Succeeded.ShouldBeTrue(string.Join(" ", created.Errors.Select(error => error.Description)));

        return user.Id;
    }

    public static async Task GrantRoleAsync(
        ApiFixture fixture,
        Guid userId,
        string role,
        CancellationToken cancellationToken)
    {
        await EnsureRoleExistsAsync(fixture, role, cancellationToken);

        await using var scope = fixture.Factory.Services.CreateAsyncScope();

        var administration = scope.ServiceProvider.GetRequiredService<IAccountAdministrationService>();
        var change = await administration.GrantRoleAsync(userId, role, cancellationToken);

        if (change.Status != AccountAdministrationStatus.Applied)
        {
            throw new InvalidOperationException(
                $"Granting role '{role}' to '{userId}' failed with {change.Status}: {change.RejectionMessage}");
        }
    }

    public static async Task LockAsAnAdministratorAsync(ApiFixture fixture, Guid userId, CancellationToken cancellationToken)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var locked = await scope.ServiceProvider.GetRequiredService<IAccountAdministrationService>()
            .LockAsync(userId, cancellationToken);

        locked.Status.ShouldBe(AccountAdministrationStatus.Applied);
    }

    private static async Task EnsureRoleExistsAsync(ApiFixture fixture, string role, CancellationToken cancellationToken)
    {
        string normalizedRole = role.ToUpperInvariant();

        await fixture.Database.ExecuteAsync(
            $"""
            INSERT INTO {DatabaseServer.Table(AuthDbContext.IdentitySchema, "Role")} ("Id", "Name", "NormalizedName", "ConcurrencyStamp")
            SELECT {DatabaseServer.Literal(Guid.CreateVersion7())}, '{role}', '{normalizedRole}', '{Guid.CreateVersion7()}'
            WHERE NOT EXISTS (
                SELECT 1 FROM {DatabaseServer.Table(AuthDbContext.IdentitySchema, "Role")} WHERE "NormalizedName" = '{normalizedRole}')
            """,
            cancellationToken);
    }
}
