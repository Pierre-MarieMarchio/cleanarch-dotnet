using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Infrastructure.Email.Common.Options;
using AppTemplate.Infrastructure.Email.Common.Smtp;
using AppTemplate.Infrastructure.Email.UnitTests.Fixtures;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MimeKit;
using Shouldly;
using Xunit;

namespace AppTemplate.Infrastructure.Email.UnitTests.Common.Smtp;

public sealed class MailKitEmailSenderTests
{
    private static readonly EmailMessage _mail = new("Subject", "<p>Body</p>", "Body");

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task SendAsync_RejectsABlankRecipientBeforeConnecting(string recipient)
    {
        await using var sender = SenderWith(ValidSender());

        await Should.ThrowAsync<ParseException>(
            () => sender.SendAsync(recipient, _mail, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("@example.invalid")]
    [InlineData("someone@")]
    [InlineData("someone@one@two.invalid")]
    [InlineData("some one@example.invalid")]
    public async Task SendAsync_RejectsAMalformedRecipientBeforeConnecting(string recipient)
    {
        await using var sender = SenderWith(ValidSender());

        await Should.ThrowAsync<ParseException>(
            () => sender.SendAsync(recipient, _mail, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task SendAsync_RefusesAFromAddressThatIsNotAnAddress()
    {
        var settings = ValidSender();
        settings.FromAddress = "@example.invalid";

        await using var sender = SenderWith(settings);

        await Should.ThrowAsync<ParseException>(
            () => sender.SendAsync("someone@example.invalid", _mail, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void AStalledRelay_HoldsEachOperationTenSecondsAtMost()
    {
        using var client = MailKitEmailSender.NewClient();

        client.Timeout.ShouldBe(10_000);
    }

    [Fact]
    public async Task TwoSendsInOneScope_OpenOneConnection_ClosedWhenTheScopeEnds()
    {
        await using var relay = SmtpRelayDouble.Start();
        await using var provider = ComposedAgainst(relay);

        await using (var scope = provider.CreateAsyncScope())
        {
            await SendAsync(scope.ServiceProvider.GetRequiredService<IEmailSender>());
            await SendAsync(scope.ServiceProvider.GetRequiredService<IEmailSender>());
        }

        relay.Mails.ShouldBe(2);
        relay.Connections.ShouldBe(1);
        relay.Quits.ShouldBe(1);
    }

    [Fact]
    public async Task TheMailLeaves_WithItsHtmlPart_AndItsTextAlternative()
    {
        await using var relay = SmtpRelayDouble.Start();
        await using var sender = SenderAgainst(relay);

        await SendAsync(sender);

        using var received = relay.LastMessage();
        received.TextBody.ShouldBe(_mail.TextBody);
        received.HtmlBody.ShouldBe(_mail.HtmlBody);
    }

    [Fact]
    public async Task AConnectionTheRelayClosedBetweenTwoMails_IsOpenedAgainOnce()
    {
        await using var relay = SmtpRelayDouble.Start(closesAfterEachMail: true);
        await using var sender = SenderAgainst(relay);

        await SendAsync(sender);
        await SendAsync(sender);

        relay.Mails.ShouldBe(2);
        relay.Connections.ShouldBe(2);
    }

    [Fact]
    public async Task AReconnectionThatFailsToo_FailsTheSend()
    {
        await using var relay = SmtpRelayDouble.Start(closesAfterEachMail: true, dropsEveryConnectionAfterTheFirst: true);
        await using var sender = SenderAgainst(relay);
        await SendAsync(sender);

        await Should.ThrowAsync<SmtpProtocolException>(() => SendAsync(sender));

        relay.Mails.ShouldBe(1);
        relay.Connections.ShouldBe(2);
    }

    [Fact]
    public async Task ClosingAConnectionTheRelayAlreadyDropped_DoesNotFailTheScope()
    {
        await using var relay = SmtpRelayDouble.Start(closesAfterEachMail: true);
        var sender = SenderAgainst(relay);
        await SendAsync(sender);

        await Should.NotThrowAsync(() => sender.DisposeAsync().AsTask());
    }

    private static Task SendAsync(IEmailSender sender) =>
        sender.SendAsync("someone@example.invalid", _mail, TestContext.Current.CancellationToken);

    private static ServiceProvider ComposedAgainst(SmtpRelayDouble relay)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(TheEnvironment.Production);
        services.AddEmailModule(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>(StringComparer.Ordinal)
            {
                ["Email:FromAddress"] = "no-reply@example.invalid",
                ["Email:Smtp:Host"] = "127.0.0.1",
                ["Email:Smtp:Port"] = relay.Port.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["Email:Smtp:Security"] = nameof(SecureSocketOptions.None),
            })
            .Build());

        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
    }

    private static MailKitEmailSender SenderAgainst(SmtpRelayDouble relay)
    {
        var loopback = ValidRelay();
        loopback.Host = "127.0.0.1";
        loopback.Port = relay.Port;
        loopback.Security = SecureSocketOptions.None;

        return SenderWith(ValidSender(), loopback);
    }

    private static MailKitEmailSender SenderWith(EmailOptions settings, EmailSmtpOptions? relay = null) =>
        new(
            new OptionsWrapper<EmailOptions>(settings),
            new OptionsWrapper<EmailSmtpOptions>(relay ?? ValidRelay()));

    private static EmailOptions ValidSender() => new()
    {
        FromAddress = "no-reply@example.invalid",
        FromName = "AppTemplate",
    };

    private static EmailSmtpOptions ValidRelay() => new()
    {
        Host = "smtp.example.invalid",
        Port = 587,
        Security = SecureSocketOptions.StartTls,
    };
}
