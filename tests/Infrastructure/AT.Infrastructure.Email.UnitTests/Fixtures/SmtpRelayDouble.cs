using System.Net;
using System.Net.Sockets;
using System.Text;
using MimeKit;

namespace AppTemplate.Infrastructure.Email.UnitTests.Fixtures;

internal sealed class SmtpRelayDouble : IAsyncDisposable
{
    private readonly bool _closesAfterEachMail;
    private readonly bool _dropsEveryConnectionAfterTheFirst;
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _stopped = new();
    private int _connections;
    private int _mails;
    private int _quits;
    private string _lastMessage = string.Empty;

    private SmtpRelayDouble(bool closesAfterEachMail, bool dropsEveryConnectionAfterTheFirst)
    {
        _closesAfterEachMail = closesAfterEachMail;
        _dropsEveryConnectionAfterTheFirst = dropsEveryConnectionAfterTheFirst;
        _listener.Start();
    }

    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    public int Connections => Volatile.Read(ref _connections);

    public int Mails => Volatile.Read(ref _mails);

    public int Quits => Volatile.Read(ref _quits);

    public MimeMessage LastMessage() =>
        MimeMessage.Load(new MemoryStream(Encoding.UTF8.GetBytes(Volatile.Read(ref _lastMessage))), _stopped.Token);

    public static SmtpRelayDouble Start(
        bool closesAfterEachMail = false,
        bool dropsEveryConnectionAfterTheFirst = false)
    {
        var relay = new SmtpRelayDouble(closesAfterEachMail, dropsEveryConnectionAfterTheFirst);
        _ = relay.AcceptAsync();

        return relay;
    }

    public async ValueTask DisposeAsync()
    {
        await _stopped.CancelAsync();
        _listener.Dispose();
        _stopped.Dispose();
    }

    private async Task AcceptAsync()
    {
        try
        {
            while (true)
            {
                var connection = await _listener.AcceptTcpClientAsync(_stopped.Token);
                _ = ServeAsync(connection, Interlocked.Increment(ref _connections));
            }
        }
        catch (Exception exception) when (exception is OperationCanceledException or ObjectDisposedException or SocketException)
        {
            // The relay double was stopped, which ends the accept loop.
        }
    }

    private async Task ServeAsync(TcpClient connection, int number)
    {
        using var socket = connection;

        if (_dropsEveryConnectionAfterTheFirst && number > 1)
        {
            return;
        }

        try
        {
            await using var stream = socket.GetStream();
            using var reader = new StreamReader(stream, Encoding.ASCII);
            await using var writer = new StreamWriter(stream, Encoding.ASCII) { NewLine = "\r\n", AutoFlush = true };

            await writer.WriteLineAsync("220 relay double ready");
            await ConverseAsync(reader, writer);
        }
        catch (IOException)
        {
            // The client closed the connection mid-conversation, leaving nothing to answer.
        }
    }

    private async Task ConverseAsync(StreamReader reader, StreamWriter writer)
    {
        while (await reader.ReadLineAsync(_stopped.Token) is { } command)
        {
            string verb = command.Split(' ', 2)[0].ToUpperInvariant();

            if (verb == "QUIT")
            {
                Interlocked.Increment(ref _quits);
                await writer.WriteLineAsync("221 bye");

                return;
            }

            if (verb == "DATA")
            {
                await writer.WriteLineAsync("354 end with <CRLF>.<CRLF>");
                await ReadMessageAsync(reader);
                Interlocked.Increment(ref _mails);
                await writer.WriteLineAsync("250 queued");

                if (_closesAfterEachMail)
                {
                    return;
                }

                continue;
            }

            await writer.WriteLineAsync(verb is "EHLO" or "HELO" ? "250 relay double" : "250 ok");
        }
    }

    private async Task ReadMessageAsync(StreamReader reader)
    {
        var message = new StringBuilder();

        while (await reader.ReadLineAsync(_stopped.Token) is { } line && line != ".")
        {
            message.Append(line.StartsWith("..", StringComparison.Ordinal) ? line[1..] : line).Append("\r\n");
        }

        Volatile.Write(ref _lastMessage, message.ToString());
    }
}
