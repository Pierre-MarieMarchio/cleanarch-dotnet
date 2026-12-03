using System.Globalization;
using AppTemplate.Application.Core.Common.Localization;
using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Application.Features.Reminders.Ports.ReminderNotifier;
using AppTemplate.Infrastructure.Core.Common.Templating;

namespace AppTemplate.Infrastructure.Email.Features.Reminders;

internal sealed class EmailReminderNotifier(
    IEmailSender emailSender,
    ICurrentLanguage currentLanguage) : IReminderNotifier
{
    private static readonly EmailTemplate _template = new(
        typeof(EmailReminderNotifier).Assembly,
        "ReminderEmailTemplate");

    public async Task NotifyAsync(
        ReminderNotification notification,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(notification);

        var mail = _template.Render(
            notification.RecipientLanguage ?? currentLanguage.Tag,
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["TodoItemTitle"] = notification.TodoItemTitle,
                ["DueAt"] = notification.DueAt.ToString("u", CultureInfo.InvariantCulture),
            });

        await emailSender.SendAsync(notification.RecipientEmail, mail, cancellationToken);
    }
}
