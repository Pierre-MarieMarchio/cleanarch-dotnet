using AppTemplate.Api.Features.Maintenance.Jobs;
using AppTemplate.Api.UnitTests.Features.BackgroundJobs.Jobs;
//#if (localAuth)
using Microsoft.Extensions.Logging;
//#endif
using Shouldly;
using Xunit;

namespace AppTemplate.Api.UnitTests.Features.Maintenance.Jobs;

public sealed class MaintenanceBackgroundServiceTests
{
    private static readonly TimeSpan _tinyInterval = TimeSpan.FromMilliseconds(20);

    //#if (localAuth)
    [Fact]
    public async Task Loop_KeepsRunning_WhenTheIdempotencyPurgeAlwaysThrows()
    {
        var idempotency = new FakeIdempotencyPurge(new InvalidOperationException("boom"));
        var refreshTokens = new FakeRefreshTokenPurge();
        var securityEvents = new FakeSecurityEventPurge();

        using var service = MaintenanceJobsHarness.Create(idempotency, refreshTokens, securityEvents, EnabledOptions());

        await service.StartAsync(CancellationToken.None);
        await BackgroundServiceProbe.WaitUntilAsync(
            () => refreshTokens.CallCount >= 3,
            "the refresh-token purge to have run three times");
        await service.StopAsync(CancellationToken.None);

        idempotency.CallCount.ShouldBeGreaterThanOrEqualTo(3);
        refreshTokens.CallCount.ShouldBeGreaterThanOrEqualTo(3);
        securityEvents.CallCount.ShouldBeGreaterThanOrEqualTo(3);
    }

    [Fact]
    public async Task Loop_NeverCallsTheRefreshTokenPurge_WhenItIsDisabled()
    {
        var idempotency = new FakeIdempotencyPurge();
        var refreshTokens = new FakeRefreshTokenPurge();
        using var service = MaintenanceJobsHarness.Create(
            idempotency, refreshTokens, new FakeSecurityEventPurge(), EnabledOptions(), refreshTokensEnabled: false);

        await service.StartAsync(CancellationToken.None);
        await BackgroundServiceProbe.WaitUntilAsync(
            () => idempotency.CallCount >= 3,
            "the idempotency purge to have run three times");
        await service.StopAsync(CancellationToken.None);

        refreshTokens.CallCount.ShouldBe(0);
        idempotency.CallCount.ShouldBeGreaterThanOrEqualTo(3);
    }

    [Fact]
    public async Task Loop_NeverCallsTheIdempotencyPurge_WhenItIsDisabled()
    {
        var idempotency = new FakeIdempotencyPurge();
        var refreshTokens = new FakeRefreshTokenPurge();
        var securityEvents = new FakeSecurityEventPurge();
        var options = EnabledOptions();
        options.PurgeExpiredIdempotencyKeysEnabled = false;

        using var service = MaintenanceJobsHarness.Create(idempotency, refreshTokens, securityEvents, options);

        await service.StartAsync(CancellationToken.None);
        await BackgroundServiceProbe.WaitUntilAsync(
            () => securityEvents.CallCount >= 3,
            "the security-event purge to have run three times");
        await service.StopAsync(CancellationToken.None);

        idempotency.CallCount.ShouldBe(0);
    }

    [Fact]
    public async Task Loop_RunsBothRegistrationPurges_OnEveryPass()
    {
        var idempotency = new FakeIdempotencyPurge();
        var pendingRegistrations = new FakePendingRegistrationPurge();
        var unconfirmedAccounts = new FakeUnconfirmedAccountPurge();

        using var service = MaintenanceJobsHarness.CreateWithRegistrationPurges(
            idempotency, pendingRegistrations, unconfirmedAccounts, EnabledOptions(), registrationPurgesEnabled: true);

        await service.StartAsync(CancellationToken.None);
        await BackgroundServiceProbe.WaitUntilAsync(
            () => pendingRegistrations.CallCount >= 3 && unconfirmedAccounts.CallCount >= 3,
            "both registration purges to have run three times");
        await service.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task Loop_NeverCallsARegistrationPurge_WhenItIsDisabled()
    {
        var idempotency = new FakeIdempotencyPurge();
        var pendingRegistrations = new FakePendingRegistrationPurge();
        var unconfirmedAccounts = new FakeUnconfirmedAccountPurge();

        using var service = MaintenanceJobsHarness.CreateWithRegistrationPurges(
            idempotency, pendingRegistrations, unconfirmedAccounts, EnabledOptions(), registrationPurgesEnabled: false);

        await service.StartAsync(CancellationToken.None);
        await BackgroundServiceProbe.WaitUntilAsync(
            () => idempotency.CallCount >= 3,
            "the idempotency purge to have run three times");
        await service.StopAsync(CancellationToken.None);

        pendingRegistrations.CallCount.ShouldBe(0);
        unconfirmedAccounts.CallCount.ShouldBe(0);
    }

    //#endif
    [Fact]
    public async Task StopAsync_ReturnsPromptly_InsteadOfWaitingOutTheInterval()
    {
        var idempotencyPurge = new HangingIdempotencyPurge();

        var options = EnabledOptions();
        options.Interval = TimeSpan.FromMinutes(10);

        using var service = MaintenanceJobsHarness.Create(
            idempotencyPurge,
            //#if (localAuth)
            new FakeRefreshTokenPurge(),
            new FakeSecurityEventPurge(),
            //#endif
            options);

        await service.StartAsync(CancellationToken.None);

        await BackgroundServiceProbe.WaitUntilAsync(
            () => idempotencyPurge.HasEntered,
            "the idempotency purge to be in flight");

        var stopTask = service.StopAsync(CancellationToken.None);
        var completed = await Task.WhenAny(stopTask, Task.Delay(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));

        completed.ShouldBe(stopTask, "StopAsync must not wait out a 10-minute interval to return");
    }
    //#if (localAuth)

    [Fact]
    public async Task DisabledPurge_IsLoggedWithWhatAccumulates_OnceAtStart()
    {
        var logger = new ConcurrentRecordingLogger<MaintenanceBackgroundService>();
        var idempotency = new FakeIdempotencyPurge();

        using var service = MaintenanceJobsHarness.Create(
            idempotency,
            new FakeRefreshTokenPurge(),
            new FakeSecurityEventPurge(),
            EnabledOptions(),
            refreshTokensEnabled: false,
            securityEventsEnabled: false,
            logger);

        await service.StartAsync(TestContext.Current.CancellationToken);
        await BackgroundServiceProbe.WaitUntilAsync(
            () => idempotency.CallCount >= 3,
            "the enabled purge to have run three times");
        await service.StopAsync(TestContext.Current.CancellationToken);

        var line = logger.Lines.Single(IsTheDisabledRefreshTokenLine);
        line.Message.ShouldContain("disabled");
        line.Message.ShouldContain("nothing else removes them");

        var securityEventsLine = logger.Lines.Single(IsTheDisabledSecurityEventsLine);
        securityEventsLine.Message.ShouldContain("disabled");
        securityEventsLine.Message.ShouldContain("nothing else removes them");
    }
    //#endif

    [Fact]
    public async Task Loop_EndsAfterAnnouncingItsStart_WhenEveryTaskIsDisabled()
    {
        var idempotency = new FakeIdempotencyPurge();
        var options = EnabledOptions();
        options.PurgeExpiredIdempotencyKeysEnabled = false;
        var logger = new ConcurrentRecordingLogger<MaintenanceBackgroundService>();

        using var service = MaintenanceJobsHarness.Create(
            idempotency,
            //#if (localAuth)
            new FakeRefreshTokenPurge(),
            new FakeSecurityEventPurge(),
            //#endif
            options,
            //#if (localAuth)
            refreshTokensEnabled: false,
            securityEventsEnabled: false,
            //#endif
            logger: logger);

        await service.StartAsync(TestContext.Current.CancellationToken);
        await BackgroundServiceProbe.WaitUntilAsync(
            () => service.ExecuteTask is { IsCompleted: true },
            "the job with nothing to run to have ended rather than wake every interval for nothing");
        await service.StopAsync(TestContext.Current.CancellationToken);

        idempotency.CallCount.ShouldBe(0);
        logger.Lines.ShouldContain(line => line.Message.Contains("every task is disabled", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Stopping_IsLogged_EvenWhenTheStopLandsMidIteration()
    {
        var idempotencyPurge = new HangingIdempotencyPurge();

        var options = EnabledOptions();
        options.Interval = TimeSpan.FromMinutes(10);
        var logger = new ConcurrentRecordingLogger<MaintenanceBackgroundService>();

        using var service = MaintenanceJobsHarness.Create(
            idempotencyPurge,
            //#if (localAuth)
            new FakeRefreshTokenPurge(),
            new FakeSecurityEventPurge(),
            //#endif
            options,
            //#if (localAuth)
            refreshTokensEnabled: true,
            securityEventsEnabled: true,
            //#endif
            logger: logger);

        await service.StartAsync(CancellationToken.None);

        await BackgroundServiceProbe.WaitUntilAsync(
            () => idempotencyPurge.HasEntered,
            "the idempotency purge to be in flight");

        await service.StopAsync(CancellationToken.None);

        logger.Lines.ShouldContain(line => line.Message.Contains(
            "Maintenance job stopping", StringComparison.Ordinal));
    }

    //#if (localAuth)
    private static bool IsTheDisabledRefreshTokenLine((LogLevel Level, string Message) line) =>
        line.Level == LogLevel.Warning
        && line.Message.Contains("expired refresh-token grants", StringComparison.Ordinal);

    private static bool IsTheDisabledSecurityEventsLine((LogLevel Level, string Message) line) =>
        line.Level == LogLevel.Warning
        && line.Message.Contains("expired security events", StringComparison.Ordinal);

    //#endif
    private static JobsMaintenanceOptions EnabledOptions() => new()
    {
        Interval = _tinyInterval,
        PurgeExpiredIdempotencyKeysEnabled = true,
    };
}
