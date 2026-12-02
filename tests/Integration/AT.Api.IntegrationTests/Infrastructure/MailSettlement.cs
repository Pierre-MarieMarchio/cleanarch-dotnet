using System.Collections.Concurrent;
using AppTemplate.Application.Core.Common.Ports;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AppTemplate.Api.IntegrationTests.Infrastructure;

public sealed class MailSettlement
{
    private const string _marker = "settlement@integration.test";

    private static readonly TimeSpan _patience = TimeSpan.FromSeconds(30);

    private readonly ConcurrentDictionary<string, TaskCompletionSource> _awaited = new(StringComparer.Ordinal);

    public async Task SettleAsync(IBackgroundEmailSender mails, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(mails);

        string subject = Guid.CreateVersion7().ToString("N");
        var arrived = _awaited.GetOrAdd(subject, _ => new(TaskCreationOptions.RunContinuationsAsynchronously));

        mails.Enqueue(_marker, new EmailMessage(subject, string.Empty, string.Empty));

        await arrived.Task.WaitAsync(_patience, cancellationToken);
        _awaited.TryRemove(subject, out _);
    }

    internal static void InterceptTheMarker(IServiceCollection services)
    {
        var recorder = services.Last(descriptor => descriptor.ServiceType == typeof(IEmailSender));

        services.AddSingleton<MailSettlement>();
        services.Replace(ServiceDescriptor.Describe(
            typeof(IEmailSender),
            provider => new MarkerInterceptingEmailSender(
                (IEmailSender)ActivatorUtilities.CreateInstance(provider, recorder.ImplementationType!),
                provider.GetRequiredService<MailSettlement>()),
            recorder.Lifetime));
    }

    private bool Receive(string recipient, string subject)
    {
        if (!string.Equals(recipient, _marker, StringComparison.Ordinal))
        {
            return false;
        }

        if (_awaited.TryGetValue(subject, out var arrived))
        {
            arrived.TrySetResult();
        }

        return true;
    }

    private sealed class MarkerInterceptingEmailSender(IEmailSender recorder, MailSettlement settlement) : IEmailSender
    {
        public Task SendAsync(
            string recipient,
            EmailMessage message,
            CancellationToken cancellationToken = default) =>
            settlement.Receive(recipient, message.Subject)
                ? Task.CompletedTask
                : recorder.SendAsync(recipient, message, cancellationToken);
    }
}
