using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Presentation.Core.Common.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AppTemplate.Presentation.Core.Common.Email;

internal sealed class EmailDelivery(
    BackgroundEmailSender queue,
    IServiceScopeFactory scopeFactory,
    ILogger<EmailDelivery> logger) : IHostedService, IDisposable
{
    private readonly CancellationTokenSource _shutdownTimedOut = new();
    private Task _delivery = Task.CompletedTask;
    private int _mailsBeingSent;

    public Task StartAsync(CancellationToken cancellationToken)
    {
        _delivery = Task.Run(DeliverUntilClosedAsync, CancellationToken.None);

        return Task.CompletedTask;
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        queue.Close();

        await using var abandon = cancellationToken.Register(_shutdownTimedOut.Cancel);
        await _delivery;
    }

    public void Dispose() => _shutdownTimedOut.Dispose();

    private async Task DeliverUntilClosedAsync()
    {
        try
        {
            while (await queue.Reader.WaitToReadAsync(_shutdownTimedOut.Token))
            {
                await TrySendWhatIsQueuedAsync(_shutdownTimedOut.Token);
            }
        }
        catch (OperationCanceledException exception) when (_shutdownTimedOut.IsCancellationRequested)
        {
            logger.LogWarning(
                exception,
                "The host stopped before the email queue drained; {Count} queued mails were not sent.",
                queue.Reader.Count + _mailsBeingSent);
        }
    }

    private async Task TrySendWhatIsQueuedAsync(CancellationToken cancellationToken)
    {
        try
        {
            await SendWhatIsQueuedAsync(cancellationToken);
        }
        catch (Exception exception) when (!IsAbandonedAtShutdown(exception, cancellationToken))
        {
            logger.LogError(exception, "The email queue failed outside a send; it goes on with the next mails.");
        }
    }

    private async Task SendWhatIsQueuedAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateBackgroundScope();

        while (queue.Reader.TryRead(out var mail))
        {
            _mailsBeingSent = 1;
            await TrySendAsync(scope.ServiceProvider, mail, cancellationToken);
            _mailsBeingSent = 0;
        }
    }

    private async Task TrySendAsync(IServiceProvider services, QueuedEmail mail, CancellationToken cancellationToken)
    {
        try
        {
            var sender = services.GetRequiredService<IEmailSender>();
            await sender.SendAsync(mail.Recipient, mail.Message, cancellationToken);
        }
        catch (Exception exception) when (!IsAbandonedAtShutdown(exception, cancellationToken))
        {
            logger.LogError(exception, "Failed to send a queued email.");
        }
    }

    private static bool IsAbandonedAtShutdown(Exception exception, CancellationToken cancellationToken) =>
        exception is OperationCanceledException && cancellationToken.IsCancellationRequested;
}
