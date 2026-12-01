namespace AppTemplate.Application.Core.Common.Ports;

public interface IBackgroundEmailSender
{
    void Enqueue(string recipient, string subject, string htmlBody);
}
