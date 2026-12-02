using AppTemplate.Application.Core.Common.Ports;

namespace AppTemplate.Infrastructure.InMemory.Common.Email;

internal sealed class InMemoryEmailSender(RecordedEmails recorded, TimeProvider timeProvider) : IEmailSender
{
    public Task SendAsync(
        string recipient,
        EmailMessage message,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        recorded.Record(new SentEmail(
            recipient,
            message.Subject,
            message.HtmlBody,
            message.TextBody,
            timeProvider.GetUtcNow()));

        return Task.CompletedTask;
    }
}
