using System.Globalization;
using AppTemplate.Application.Auth.Common.Policies;
using AppTemplate.Application.Auth.Features.SecurityEvents.Ports.SecurityEventLog;
using AppTemplate.Application.Core.Common.Events;
using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Domain.Core.Common.Events;
using AppTemplate.Infrastructure.Auth.Common.Contexts;
using AppTemplate.Infrastructure.Auth.Common.Identity;
using AppTemplate.Infrastructure.Auth.Features.Accounts.Configuration.Seeding;
using AppTemplate.Infrastructure.Auth.IntegrationTests.Fixtures;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Shouldly;
using Xunit;

namespace AppTemplate.Infrastructure.Auth.IntegrationTests.Features.Accounts.Configuration.Seeding;

public sealed class IdentitySeederTests(GrantTableFixture fixture) : IClassFixture<GrantTableFixture>
{
    private const string _adminPassword = "Seeded!Admin9";

    private const string _otherPassword = "Someone!Else7";

    private readonly ISecurityEventLog _securityEventLog = Substitute.For<ISecurityEventLog>();

    private readonly IDomainEventPublisher _domainEvents = Substitute.For<IDomainEventPublisher>();

    private static CancellationToken TestToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AnUnconfirmedAccountAtTheAdminAddress_IsReplaced_AndAnnouncedAsDeleted()
    {
        string email = AnAddress();
        Guid legacy = await GivenAnUnconfirmedAccountAsync(email);

        await SeedAsync(email);

        var admin = await FindAsync(email);
        admin.ShouldNotBeNull();
        admin.Id.ShouldNotBe(legacy);
        admin.EmailConfirmed.ShouldBeTrue();
        (await ChecksPasswordAsync(admin.Id, _adminPassword)).ShouldBeTrue();
        (await ChecksPasswordAsync(admin.Id, _otherPassword))
            .ShouldBeFalse("the seeded administrator must not keep a password someone else chose.");
        (await IsAdministratorAsync(admin.Id)).ShouldBeTrue();
        await _securityEventLog.Received(1).RecordAsync(
            Arg.Is<SecurityEvent>(e => e.Kind == SecurityEventKind.AccountDeleted && e.UserId == legacy));
        await _domainEvents.Received(1).PublishAsync(
            Arg.Is<UserAccountDeleted>(e => e.UserId.Value == legacy),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AConfirmedAccountAtTheAdminAddress_IsKept_AndNothingIsAnnounced()
    {
        var owner = await fixture.CreateUserAsync(TestToken);

        await SeedAsync(owner.Email!);

        var admin = await FindAsync(owner.Email!);
        admin!.Id.ShouldBe(owner.Id);
        (await IsAdministratorAsync(owner.Id)).ShouldBeTrue();
        await _securityEventLog.DidNotReceiveWithAnyArgs().RecordAsync(default!);
        await _domainEvents.DidNotReceive().PublishAsync(Arg.Any<IDomainEvent>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AFreeAdminAddress_GetsAConfirmedAdministrator_AndNothingIsAnnounced()
    {
        string email = AnAddress();

        await SeedAsync(email);

        var admin = await FindAsync(email);
        admin.ShouldNotBeNull();
        admin.EmailConfirmed.ShouldBeTrue();
        (await ChecksPasswordAsync(admin.Id, _adminPassword)).ShouldBeTrue();
        (await IsAdministratorAsync(admin.Id)).ShouldBeTrue();
        await _securityEventLog.DidNotReceiveWithAnyArgs().RecordAsync(default!);
    }

    private async Task SeedAsync(string email)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var environment = Substitute.For<IHostEnvironment>();
        environment.EnvironmentName.Returns(Environments.Development);

        var seeder = new IdentitySeeder(
            services.GetRequiredService<UserManager<AppUser>>(),
            services.GetRequiredService<RoleManager<AppRole>>(),
            new AccountDeletionPolicy(_securityEventLog, _domainEvents, TimeProvider.System),
            Microsoft.Extensions.Options.Options.Create(new IdentitySeedOptions
            {
                Enabled = true,
                AdminEmail = email,
                AdminPassword = _adminPassword,
            }),
            environment,
            TimeProvider.System,
            NullLogger<IdentitySeeder>.Instance);

        await seeder.SeedAsync(TestToken);
    }

    private async Task<Guid> GivenAnUnconfirmedAccountAsync(string email)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var user = new AppUser { UserName = email, Email = email };

        (await users.CreateAsync(user, _otherPassword)).Succeeded.ShouldBeTrue();

        return user.Id;
    }

    private async Task<AppUser?> FindAsync(string email)
    {
        await using var scope = fixture.Services.CreateAsyncScope();

        return await scope.ServiceProvider.GetRequiredService<AuthDbContext>().Users
            .AsNoTracking()
            .SingleOrDefaultAsync(user => user.Email == email, TestToken);
    }

    private async Task<bool> ChecksPasswordAsync(Guid userId, string password)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var user = await users.FindByIdAsync(userId.ToString());

        return await users.CheckPasswordAsync(user!, password);
    }

    private async Task<bool> IsAdministratorAsync(Guid userId)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var user = await users.FindByIdAsync(userId.ToString());

        return await users.IsInRoleAsync(user!, IdentitySeeder.AdminRoleName);
    }

    private static string AnAddress() =>
        $"seeded-{Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture)[..12]}@identity.test";
}
