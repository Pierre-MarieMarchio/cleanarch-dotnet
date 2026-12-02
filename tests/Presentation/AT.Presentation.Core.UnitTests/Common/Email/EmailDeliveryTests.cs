using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Presentation.Core.Common.Email;
using AppTemplate.Presentation.Core.UnitTests.TestDoubles;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Shouldly;
using Xunit;

namespace AppTemplate.Presentation.Core.UnitTests.Common.Email;

public sealed class EmailDeliveryTests
{
    private static readonly TimeSpan _patience = TimeSpan.FromSeconds(10);

    private static readonly EmailMessage _mail = new("Subject", "<p>Body</p>", "Body");

    private static CancellationToken TestToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task TheMailsStillQueuedAtShutdown_AllLeaveBeforeTheHostStops()
    {
        var relay = new Relay { Holds = true };
        await using var host = Host.With(relay);

        host.Queue("one@example.test", "two@example.test", "three@example.test");
        await host.Delivery.StartAsync(TestToken);
        await relay.Reached.WaitAsync(_patience, TestToken);
        var stopping = host.Delivery.StopAsync(TestToken);
        relay.Release();
        await stopping.WaitAsync(_patience, TestToken);

        relay.Delivered.ShouldBe(["one@example.test", "two@example.test", "three@example.test"]);
    }

    [Fact]
    public async Task AShutdownTimeoutThatElapses_AbandonsTheMailTheRelayHolds_AndCountsIt()
    {
        var relay = new Relay { Holds = true };
        await using var host = Host.With(relay);
        using var timedOut = new CancellationTokenSource();

        host.Queue("held@example.test", "never@example.test");
        await host.Delivery.StartAsync(TestToken);
        await relay.Reached.WaitAsync(_patience, TestToken);
        await timedOut.CancelAsync();

        await host.Delivery.StopAsync(timedOut.Token).WaitAsync(_patience, TestToken);

        relay.Delivered.ShouldBeEmpty();
        host.Logs.Entries.ShouldContain(entry => entry.Level == LogLevel.Warning && entry.Message.Contains("; 2 queued mails were not sent"));
    }

    [Fact]
    public async Task AFailedSend_IsLogged_AndTheNextMailStillLeaves()
    {
        var relay = new Relay { Refuses = "refused@example.test" };
        await using var host = Host.With(relay);

        host.Queue("refused@example.test", "accepted@example.test");
        await host.Delivery.StartAsync(TestToken);
        await host.Delivery.StopAsync(TestToken);

        relay.Delivered.ShouldBe(["accepted@example.test"]);
        host.Logs.Entries.ShouldContain(entry => entry.Level == LogLevel.Error);
    }

    [Fact]
    public async Task ASendCancelledWhileTheHostRuns_IsLogged_AndTheNextMailStillLeaves()
    {
        var relay = new Relay { Cancels = "cancelled@example.test" };
        await using var host = Host.With(relay);

        host.Queue("cancelled@example.test", "accepted@example.test");
        await host.Delivery.StartAsync(TestToken);
        await host.Delivery.StopAsync(TestToken);

        relay.Delivered.ShouldBe(["accepted@example.test"]);
        host.Logs.Entries.ShouldContain(entry => entry.Level == LogLevel.Error);
    }

    [Fact]
    public async Task AQueuedMail_ReachesTheRelayWithItsHtmlAndItsTextParts()
    {
        var relay = new Relay();
        await using var host = Host.With(relay);

        host.Queue("someone@example.test");
        await host.Delivery.StartAsync(TestToken);
        await host.Delivery.StopAsync(TestToken);

        relay.Messages.ShouldHaveSingleItem().ShouldBe(_mail);
    }

    private sealed class Host(ServiceProvider services) : IAsyncDisposable
    {
        public EmailDelivery Delivery { get; } =
            services.GetServices<IHostedService>().OfType<EmailDelivery>().Single();

        public RecordingLogger<EmailDelivery> Logs { get; } =
            services.GetRequiredService<RecordingLogger<EmailDelivery>>();

        public static Host With(Relay relay)
        {
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddSingleton<RecordingLogger<EmailDelivery>>();
            services.AddSingleton<ILogger<EmailDelivery>>(provider =>
                provider.GetRequiredService<RecordingLogger<EmailDelivery>>());
            services.AddBackgroundEmailSender();
            services.AddScoped<IEmailSender>(_ => relay);

            return new Host(services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true }));
        }

        public void Queue(params string[] recipients)
        {
            var queue = services.GetRequiredService<IBackgroundEmailSender>();

            foreach (string recipient in recipients)
            {
                queue.Enqueue(recipient, _mail);
            }
        }

        public ValueTask DisposeAsync() => services.DisposeAsync();
    }

    private sealed class Relay : IEmailSender
    {
        private readonly TaskCompletionSource _reached = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public bool Holds { get; init; }

        public string? Refuses { get; init; }

        public string? Cancels { get; init; }

        public List<string> Delivered { get; } = [];

        public List<EmailMessage> Messages { get; } = [];

        public Task Reached => _reached.Task;

        public async Task SendAsync(
            string recipient,
            EmailMessage message,
            CancellationToken cancellationToken = default)
        {
            _reached.TrySetResult();

            if (Holds)
            {
                await _released.Task.WaitAsync(cancellationToken);
            }

            if (recipient == Refuses)
            {
                throw new InvalidOperationException("The relay refused the mail.");
            }

            if (recipient == Cancels)
            {
                throw new TaskCanceledException("The relay timed out.");
            }

            Delivered.Add(recipient);
            Messages.Add(message);
        }

        public void Release() => _released.TrySetResult();
    }
}
