using AppTemplate.Api.UnitTests.TestSupport;
//#if (localAuth)
using AppTemplate.Application.Auth.Features.Accounts.Ports.AccountEmails;
//#endif
//#if (reminders)
using AppTemplate.Application.Features.Reminders.Ports.ReminderNotifier;
using AppTemplate.Application.Features.Reminders.Ports.ReminderRecipients;
using AppTemplate.Domain.Core.Common.Primitives;
//#endif
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace AppTemplate.Api.UnitTests.Common.Localization;

public sealed class MailLanguageTests
{
    private static CancellationToken TestToken => TestContext.Current.CancellationToken;
    //#if (reminders)

    [Fact]
    public async Task AReminderSentFromABackgroundScope_IsWrittenInEachHostsConfiguredLanguage()
    {
        await using var french = LanguageHost.Build("fr");
        await using var english = LanguageHost.Build("en");

        await SendAReminderAsync(french);
        await SendAReminderAsync(english);

        french.Mails.Subjects.ShouldBe(["Rappel"]);
        english.Mails.Subjects.ShouldBe(["Reminder"]);
    }
    //#endif
    //#if (localAuth)

    [Theory]
    [InlineData("en", "fr-CA, en;q=0.5", "Vous avez déjà un compte")]
    [InlineData("fr", "en", "You already have an account")]
    [InlineData("fr", null, "Vous avez déjà un compte")]
    [InlineData("fr", "*, fr_CA", "Vous avez déjà un compte")]
    public async Task AnAccountMail_IsWrittenInTheRequestsLanguage_OrTheConfiguredOne(
        string defaultCulture,
        string? acceptLanguage,
        string subject)
    {
        await using var host = LanguageHost.Build(defaultCulture);
        await using var request = host.RequestScope(acceptLanguage);

        var mail = await request.ServiceProvider.GetRequiredService<IAccountEmailFactory>()
            .CreateAlreadyRegisteredAsync("someone@example.test", TestToken);

        mail.Subject.ShouldBe(subject);
    }
    //#endif
    //#if (reminders)

    private static async Task SendAReminderAsync(LanguageHost host)
    {
        await using var job = host.BackgroundScope();

        await job.ServiceProvider.GetRequiredService<IReminderNotifier>().NotifyAsync(
            new ReminderNotification(
                UserId.Create(Guid.NewGuid()),
                new ReminderRecipient("Someone", "someone@example.test"),
                Guid.NewGuid(),
                DateTimeOffset.UnixEpoch),
            TestToken);
    }
    //#endif
}
