using AppTemplate.Application.Core.Common.Ports;

namespace AppTemplate.Infrastructure.Email.Common.Options;

internal sealed class NoTransportEmailSender : IEmailSender
{
    public Task SendAsync(string recipient, EmailMessage message, CancellationToken cancellationToken = default) =>
        Task.FromException(new InvalidOperationException(
            $"'{EmailOptions.SectionName}:Transport' is '{EmailTransports.None}', so this host sends no mail. " +
            "Name a transport that sends, with its settings, before anything sends mail."));
}
