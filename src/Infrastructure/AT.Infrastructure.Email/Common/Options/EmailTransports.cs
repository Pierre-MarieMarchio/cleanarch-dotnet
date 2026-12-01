using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Infrastructure.Email.Common.Http;
using AppTemplate.Infrastructure.Email.Common.Smtp;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace AppTemplate.Infrastructure.Email.Common.Options;

internal static class EmailTransports
{
    public const string Smtp = "Smtp";

    public const string Postmark = "Postmark";

    public const string None = "None";

    private static readonly Dictionary<string, Action<IServiceCollection, IConfiguration>> _registrations =
        new(StringComparer.OrdinalIgnoreCase)
        {
            [Smtp] = AddSmtp,
            [Postmark] = AddPostmark,
            [None] = AddNone,
        };

    public static void Add(IServiceCollection services, IConfiguration configuration)
    {
        string transport = NamedIn(configuration);

        if (!_registrations.TryGetValue(transport, out var register))
        {
            throw new InvalidOperationException(
                $"'{EmailOptions.SectionName}:Transport' is '{transport}', which names no transport this " +
                $"module implements. Use one of: {string.Join(", ", _registrations.Keys.Select(name => $"'{name}'"))}.");
        }

        register(services, configuration);
    }

    private static string NamedIn(IConfiguration configuration)
    {
        string? configured = configuration[$"{EmailOptions.SectionName}:Transport"];

        return string.IsNullOrWhiteSpace(configured) ? Smtp : configured.Trim();
    }

    private static void AddSmtp(IServiceCollection services, IConfiguration configuration)
    {
        RequireASender(services);

        services.AddOptions<EmailSmtpOptions>()
            .Bind(configuration.GetSection(EmailSmtpOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<EmailSmtpOptions>, EmailSmtpOptionsValidator>();

        services.AddScoped<IEmailSender, MailKitEmailSender>();
    }

    private static void AddPostmark(IServiceCollection services, IConfiguration configuration)
    {
        RequireASender(services);

        services.AddOptions<EmailPostmarkOptions>()
            .Bind(configuration.GetSection(EmailPostmarkOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<EmailPostmarkOptions>, EmailPostmarkOptionsValidator>();

        services.AddHttpClient<IEmailSender, PostmarkEmailSender>(
            nameof(PostmarkEmailSender),
            (serviceProvider, client) =>
                client.BaseAddress = SendEndpoint(
                    serviceProvider.GetRequiredService<IOptions<EmailPostmarkOptions>>().Value));
    }

    private static void AddNone(IServiceCollection services, IConfiguration configuration) =>
        services.AddSingleton<IEmailSender, NoTransportEmailSender>();

    private static void RequireASender(IServiceCollection services) =>
        services.AddSingleton<IValidateOptions<EmailOptions>, EmailOptionsValidator>();

    private static Uri SendEndpoint(EmailPostmarkOptions options) =>
        new(options.ApiBaseUrl.EndsWith('/') ? options.ApiBaseUrl : options.ApiBaseUrl + "/");
}
