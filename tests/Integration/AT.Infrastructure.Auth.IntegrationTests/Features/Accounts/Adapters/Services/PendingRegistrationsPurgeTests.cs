using System.Data;
using System.Globalization;
using AppTemplate.Application.Auth.Features.Accounts.Ports.PendingRegistrations;
using AppTemplate.Infrastructure.Auth.Common.Contexts;
using AppTemplate.Infrastructure.Auth.Features.Accounts.Configuration.Options;
using AppTemplate.Infrastructure.Auth.IntegrationTests.Fixtures;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Shouldly;
using Xunit;

namespace AppTemplate.Infrastructure.Auth.IntegrationTests.Features.Accounts.Adapters.Services;

public sealed class PendingRegistrationsPurgeTests(GrantTableFixture fixture)
    : IClassFixture<GrantTableFixture>, IAsyncDisposable
{
    private const string _password = "Correct!Horse9";

    private static readonly RegistrationOptions _limits = new();

    private static readonly TimeSpan _day = TimeSpan.FromDays(1);

    private static readonly string _table = DatabaseServer.Table(AuthDbContext.IdentitySchema, "PendingRegistrations");

    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 3, 2, 9, 0, 0, TimeSpan.Zero));

    private ServiceProvider? _services;

    private static CancellationToken TestToken => TestContext.Current.CancellationToken;

    private ServiceProvider Services => _services ??= fixture.ComposeWith(
        services => services.AddSingleton<TimeProvider>(_clock));

    public async ValueTask DisposeAsync()
    {
        if (_services is not null)
        {
            await _services.DisposeAsync();
        }
    }

    [Fact]
    public async Task ADeadRegistration_StaysUntilItsLastCodeIsADayOld()
    {
        string email = AnAddress();
        var issuedAt = _clock.GetUtcNow();
        await StartAsync(email);

        _clock.Advance(_limits.AttemptLifetime);
        await PurgeAsync();
        (await CountAsync(email)).ShouldBe(1, "a dead registration still counts against its address's daily budget.");

        _clock.SetUtcNow(issuedAt + _day - TimeSpan.FromSeconds(1));
        await PurgeAsync();
        (await CountAsync(email)).ShouldBe(1);

        _clock.SetUtcNow(issuedAt + _day);
        await PurgeAsync();
        (await CountAsync(email)).ShouldBe(0);
    }

    [Fact]
    public async Task AResentCode_DelaysThePurge_ByADayFromTheResend()
    {
        string email = AnAddress();
        var started = await StartAsync(email);

        _clock.Advance(TimeSpan.FromMinutes(30));
        var resentAt = _clock.GetUtcNow();
        (await ResendAsync(started.RegistrationId)).Status.ShouldBe(RegistrationResendStatus.CodeIssued);

        _clock.SetUtcNow(resentAt + _day - TimeSpan.FromSeconds(1));
        await PurgeAsync();
        (await CountAsync(email)).ShouldBe(1);

        _clock.SetUtcNow(resentAt + _day);
        await PurgeAsync();
        (await CountAsync(email)).ShouldBe(0);
    }

    [Fact]
    public async Task ALiveRegistration_IsNeverPurged()
    {
        string email = AnAddress();
        await StartAsync(email);

        _clock.Advance(_limits.AttemptLifetime - TimeSpan.FromSeconds(1));

        (await PurgeAsync()).ShouldBe(0);
        (await CountAsync(email)).ShouldBe(1);
    }

    [Fact]
    public async Task ThePurge_KeepsTheDailyBudgetSpent_AndRemovesWhatItWouldNoLongerCount()
    {
        string email = AnAddress();
        var firstIssuedAt = _clock.GetUtcNow();

        for (int hour = 0; hour < _limits.MaxCodesPerDay / _limits.MaxCodesPerHour; hour++)
        {
            for (int start = 0; start < _limits.MaxCodesPerHour; start++)
            {
                (await StartAsync(email)).Status.ShouldBe(RegistrationStartStatus.CodeIssued);
            }

            _clock.Advance(TimeSpan.FromMinutes(61));
        }

        await PurgeAsync();

        (await StartAsync(email)).Status.ShouldBe(
            RegistrationStartStatus.Withheld,
            "purging every dead registration at once would hand the address its day's codes back.");

        _clock.SetUtcNow(firstIssuedAt + _day);
        (await PurgeAsync()).ShouldBeGreaterThanOrEqualTo(_limits.MaxCodesPerHour);
        (await CountAsync(email)).ShouldBe(_limits.MaxCodesPerDay - _limits.MaxCodesPerHour);
    }

    [Fact]
    public async Task ThePurge_RunTwice_RemovesNothingTheSecondTime()
    {
        string email = AnAddress();
        await StartAsync(email);

        _clock.Advance(_day);

        (await PurgeAsync()).ShouldBeGreaterThanOrEqualTo(1);
        (await PurgeAsync()).ShouldBe(0);
        (await CountAsync(email)).ShouldBe(0);
    }

    private async Task<RegistrationStartOutcome> StartAsync(string email)
    {
        await using var scope = Services.CreateAsyncScope();

        return await scope.ServiceProvider.GetRequiredService<IPendingRegistrations>()
            .StartAsync(email, _password, TestToken);
    }

    private async Task<RegistrationResendOutcome> ResendAsync(string registrationId)
    {
        await using var scope = Services.CreateAsyncScope();

        return await scope.ServiceProvider.GetRequiredService<IPendingRegistrations>()
            .ResendAsync(registrationId, TestToken);
    }

    private async Task<int> PurgeAsync()
    {
        await using var scope = Services.CreateAsyncScope();

        return await scope.ServiceProvider.GetRequiredService<IPendingRegistrations>()
            .PurgeExpiredAsync(_clock.GetUtcNow(), TestToken);
    }

    private async Task<int> CountAsync(string email)
    {
        await using var scope = Services.CreateAsyncScope();
        var connection = scope.ServiceProvider.GetRequiredService<AuthDbContext>().Database.GetDbConnection();

        if (connection.State != ConnectionState.Open)
        {
            await connection.OpenAsync(TestToken);
        }

        await using var command = connection.CreateCommand();
        command.CommandText = $"""SELECT count(*) FROM {_table} WHERE "NormalizedEmail" = @normalizedEmail""";

        var parameter = command.CreateParameter();
        parameter.ParameterName = "normalizedEmail";
        parameter.Value = email.ToUpperInvariant();
        command.Parameters.Add(parameter);

        return Convert.ToInt32(await command.ExecuteScalarAsync(TestToken), CultureInfo.InvariantCulture);
    }

    private static string AnAddress() =>
        $"purge-{Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture)[..12]}@identity.test";
}
