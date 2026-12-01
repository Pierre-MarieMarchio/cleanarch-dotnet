using System.Threading.Channels;
using AppTemplate.Application.Core.Common.Ports;
using Microsoft.Extensions.Logging;

namespace AppTemplate.Presentation.Core.Common.Email;

internal sealed class BackgroundEmailSender : IBackgroundEmailSender
{
    internal const int Capacity = 1_000;

    private readonly Channel<QueuedEmail> _channel;
    private readonly ILogger<BackgroundEmailSender> _logger;

    public BackgroundEmailSender(ILogger<BackgroundEmailSender> logger)
        : this(Capacity, logger)
    {
    }

    internal BackgroundEmailSender(int capacity, ILogger<BackgroundEmailSender> logger)
    {
        _channel = Channel.CreateBounded<QueuedEmail>(
            new BoundedChannelOptions(capacity) { SingleReader = true, FullMode = BoundedChannelFullMode.Wait });
        _logger = logger;
    }

    internal ChannelReader<QueuedEmail> Reader => _channel.Reader;

    public void Enqueue(string recipient, EmailMessage message)
    {
        if (!_channel.Writer.TryWrite(new QueuedEmail(recipient, message)))
        {
            _logger.LogWarning("The email queue is full or closed, so a mail was dropped.");
        }
    }

    internal void Close() => _channel.Writer.TryComplete();
}

internal sealed record QueuedEmail(string Recipient, EmailMessage Message);
