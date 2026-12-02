namespace AppTemplate.Application.Core.Common.Ports;

public interface IEmailSender
{
    Task SendAsync(string recipient, EmailMessage message, CancellationToken cancellationToken = default);
}
