using System.Net.Sockets;
using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Infrastructure.Email.Common.Options;
using MailKit;
using MailKit.Net.Smtp;
using Microsoft.Extensions.Options;
using MimeKit;

namespace AppTemplate.Infrastructure.Email.Common.Smtp;

internal sealed class MailKitEmailSender(IOptions<EmailOptions> email, IOptions<EmailSmtpOptions> smtp)
    : IEmailSender, IAsyncDisposable, IDisposable
{
    internal static readonly TimeSpan RelayTimeout = TimeSpan.FromSeconds(10);

    private readonly SmtpClient _client = NewClient();

    public async Task SendAsync(
        string recipient,
        string subject,
        string htmlBody,
        CancellationToken cancellationToken = default)
    {
        using var message = Compose(recipient, subject, htmlBody);

        try
        {
            await EnsureConnectedAsync(cancellationToken);
            await _client.SendAsync(new SendRequest(message), cancellationToken);
        }
        catch
        {
            await DropConnectionAsync();
            throw;
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _client.DisconnectAsync(quit: true, CancellationToken.None);
        _client.Dispose();
    }

    public void Dispose()
    {
        _client.Disconnect(quit: true, CancellationToken.None);
        _client.Dispose();
    }

    internal static SmtpClient NewClient() => new() { Timeout = (int)RelayTimeout.TotalMilliseconds };

    private MimeMessage Compose(string recipient, string subject, string htmlBody)
    {
        var sender = email.Value;

        var message = new MimeMessage();
        message.From.Add(new MailboxAddress(sender.FromName, sender.FromAddress));
        message.To.Add(MailboxAddress.Parse(recipient));
        message.Subject = subject;
        message.Body = new BodyBuilder { HtmlBody = htmlBody }.ToMessageBody();

        return message;
    }

    private async Task EnsureConnectedAsync(CancellationToken cancellationToken)
    {
        if (_client.IsConnected && await StillOpenAsync(cancellationToken))
        {
            return;
        }

        await ConnectAsync(cancellationToken);
    }

    private async Task<bool> StillOpenAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _client.NoOpAsync(cancellationToken);

            return true;
        }
        catch (Exception exception) when (IsConnectionFailure(exception))
        {
            await DropConnectionAsync();

            return false;
        }
    }

    private async Task ConnectAsync(CancellationToken cancellationToken)
    {
        var relay = smtp.Value;

        await _client.ConnectAsync(relay.Host, relay.Port, relay.Security, cancellationToken);

        if (!string.IsNullOrWhiteSpace(relay.UserName))
        {
            await _client.AuthenticateAsync(relay.UserName, relay.Password ?? string.Empty, cancellationToken);
        }
    }

    private Task DropConnectionAsync() => _client.DisconnectAsync(quit: false, CancellationToken.None);

    private static bool IsConnectionFailure(Exception exception) =>
        exception is IOException or SocketException or TimeoutException or ProtocolException or CommandException;
}
