using AppTemplate.Application.Core.Common.Localization;
using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Application.Features.Reminders.Ports.ReminderNotifier;
using AppTemplate.Domain.Core.Common.Primitives;
using AppTemplate.Infrastructure.Email.Features.Reminders;
using Shouldly;
using Xunit;

namespace AppTemplate.Infrastructure.Email.UnitTests.Features.Reminders;

public sealed class EmailReminderNotifierTests
{
    private const string _address = "someone@example.test";

    private readonly RecordingSender _sender = new();

    private static CancellationToken TestToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task TheMail_NamesTheItemInItsSubjectAndBody_InTheRecipientsLanguage_AndGreetsNobodyByAddress()
    {
        await Notifier(hostLanguage: "en").NotifyAsync(Notification("fr-CA", "Arroser <les> plantes"), TestToken);

        var (recipient, mail) = _sender.Sent.ShouldHaveSingleItem();
        recipient.ShouldBe(_address);
        mail.Subject.ShouldBe("Rappel : Arroser <les> plantes");
        mail.HtmlBody.ShouldContain("Arroser &lt;les&gt; plantes");
        mail.TextBody.ShouldStartWith("Bonjour,");
        mail.HtmlBody.ShouldNotContain(_address);
    }

    [Fact]
    public async Task ARecipientWithNoLanguage_IsWrittenInTheHostsLanguage()
    {
        await Notifier(hostLanguage: "fr").NotifyAsync(Notification(language: null, "Water the plants"), TestToken);

        _sender.Sent.ShouldHaveSingleItem().Message.Subject.ShouldBe("Rappel : Water the plants");
    }

    private EmailReminderNotifier Notifier(string hostLanguage) => new(_sender, new FixedLanguage(hostLanguage));

    private static ReminderNotification Notification(string? language, string title) =>
        new(UserId.Create(Guid.CreateVersion7()), _address, language, Guid.CreateVersion7(), title, DateTimeOffset.UnixEpoch);

    private sealed class FixedLanguage(string tag) : ICurrentLanguage
    {
        public string Tag => tag;
    }

    private sealed class RecordingSender : IEmailSender
    {
        public List<(string Recipient, EmailMessage Message)> Sent { get; } = [];

        public Task SendAsync(string recipient, EmailMessage message, CancellationToken cancellationToken = default)
        {
            Sent.Add((recipient, message));

            return Task.CompletedTask;
        }
    }
}
