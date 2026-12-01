using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Infrastructure.Email.Common.Http;
using AppTemplate.Infrastructure.Email.Common.Options;
using AppTemplate.Infrastructure.Email.Common.Smtp;
using AppTemplate.Infrastructure.Email.UnitTests.Fixtures;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Options;
using Shouldly;
using Xunit;

namespace AppTemplate.Infrastructure.Email.UnitTests;

public sealed class EmailModuleTests
{
    [Fact]
    public void AddEmailModule_ComposesTheSmtpSenderWhenNoTransportIsNamed() =>
        SenderIn(Compose(SmtpSettings())).ShouldBeOfType<MailKitEmailSender>();

    [Theory]
    [InlineData("Smtp")]
    [InlineData("smtp")]
    [InlineData("  SMTP  ")]
    public void AddEmailModule_ComposesTheSmtpSenderWhenItIsNamed(string transport)
    {
        var settings = SmtpSettings();
        settings["Email:Transport"] = transport;

        SenderIn(Compose(settings)).ShouldBeOfType<MailKitEmailSender>();
    }

    [Theory]
    [InlineData("Postmark")]
    [InlineData("postmark")]
    public void AddEmailModule_ComposesTheHttpSenderWhenItIsNamed(string transport)
    {
        var settings = PostmarkSettings();
        settings["Email:Transport"] = transport;

        SenderIn(Compose(settings)).ShouldBeOfType<PostmarkEmailSender>();
    }

    [Theory]
    [InlineData("Postmrak")]
    [InlineData("SendGrid")]
    [InlineData("Http")]
    public void AddEmailModule_RefusesToComposeATransportItDoesNotImplement(string transport)
    {
        var settings = PostmarkSettings();
        settings["Email:Transport"] = transport;

        var refusal = Should.Throw<InvalidOperationException>(() => Compose(settings));

        refusal.Message.ShouldBe(
            $"'Email:Transport' is '{transport}', which names no transport this module implements. " +
            "Use one of: 'Smtp', 'Postmark', 'None'.");
    }

    [Theory]
    [InlineData("Email:Host", "'Email:Host' is now 'Email:Smtp:Host' (Email__Smtp__Host)")]
    [InlineData("Email:AllowInsecureTransport", "'Email:AllowInsecureTransport' is now 'Email:Smtp:AllowInsecureTransport'")]
    [InlineData("Postmark:ServerToken", "'Postmark' is now 'Email:Postmark' (Email__Postmark)")]
    public void AddEmailModule_RefusesARenamedKeyAndNamesTheKeyThatReplacesIt(string retired, string named)
    {
        var settings = SmtpSettings();
        settings[retired] = string.Empty;

        Should.Throw<InvalidOperationException>(() => Compose(settings)).Message.ShouldContain(named);
    }

    [Fact]
    public void AddEmailModule_StartsOnTheNoneTransportWithNeitherRelayNorSender()
    {
        var provider = Compose(new(StringComparer.Ordinal) { ["Email:Transport"] = EmailTransports.None });

        Should.NotThrow(() => provider.GetRequiredService<IStartupValidator>().Validate());
        SenderIn(provider).ShouldBeOfType<NoTransportEmailSender>();
    }

    [Fact]
    public void AddEmailModule_RefusesToStartOnTheSmtpTransportWithNoRelay()
    {
        var settings = SmtpSettings();
        settings.Remove("Email:Smtp:Host");

        Should.Throw<OptionsValidationException>(() => Compose(settings).GetRequiredService<IStartupValidator>().Validate())
            .Message.ShouldBe("'Email:Smtp:Host' is required.");
    }

    [Fact]
    public void AddEmailModule_StartsOnTheHttpTransportWithNoRelayConfiguredAtAll()
    {
        var provider = Compose(PostmarkSettings());

        Should.NotThrow(() => provider.GetRequiredService<IOptions<EmailOptions>>().Value);
    }

    [Fact]
    public void AddEmailModule_BindsNoProviderCredentialWhenTheTransportIsSmtp()
    {
        var provider = Compose(SmtpSettings());

        provider.GetService<IValidateOptions<EmailPostmarkOptions>>().ShouldBeNull();
    }

    [Fact]
    public void AddEmailModule_NarrowsNothingAboutTheFactorysHeaderRedaction()
    {
        var client = HttpClientOptionsFor(Compose(PostmarkSettings()));

        client.ShouldRedactHeaderValue.ShouldNotBeNull();
        client.ShouldRedactHeaderValue(PostmarkEmailSender.ServerTokenHeader).ShouldBeTrue();
    }

    [Fact]
    public void TheRedactionRule_IsSensitive_AndSeesARedactionSetNarrowedToOtherHeaders()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddEmailModule(new ConfigurationBuilder().AddInMemoryCollection(PostmarkSettings()).Build());
        services.AddHttpClient(nameof(PostmarkEmailSender)).RedactLoggedHeaders(["Accept"]);

        HttpClientOptionsFor(services.BuildServiceProvider())
            .ShouldRedactHeaderValue(PostmarkEmailSender.ServerTokenHeader)
            .ShouldBeFalse();
    }

    private static HttpClientFactoryOptions HttpClientOptionsFor(ServiceProvider provider) =>
        provider
            .GetRequiredService<IOptionsMonitor<HttpClientFactoryOptions>>()
            .Get(nameof(PostmarkEmailSender));

    private static IEmailSender SenderIn(ServiceProvider provider) =>
        provider.GetRequiredService<IEmailSender>();

    private static ServiceProvider Compose(Dictionary<string, string?> settings)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(TheEnvironment.Production);

        services.AddEmailModule(new ConfigurationBuilder().AddInMemoryCollection(settings).Build());

        return services.BuildServiceProvider();
    }

    private static Dictionary<string, string?> SmtpSettings() =>
        new(StringComparer.Ordinal)
        {
            ["Email:Smtp:Host"] = "smtp.example.invalid",
            ["Email:Smtp:Port"] = "587",
            ["Email:Smtp:Security"] = "StartTls",
            ["Email:FromAddress"] = "no-reply@example.invalid",
            ["Email:FromName"] = "AppTemplate",
        };

    private static Dictionary<string, string?> PostmarkSettings() =>
        new(StringComparer.Ordinal)
        {
            ["Email:Transport"] = EmailTransports.Postmark,
            ["Email:FromAddress"] = "no-reply@example.invalid",
            ["Email:FromName"] = "AppTemplate",
            ["Email:Postmark:ServerToken"] = "postmark-server-token-3f9c1a7e",
        };
}
