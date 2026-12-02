using MailKit.Security;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace AppTemplate.Infrastructure.Email.Common.Smtp;

public sealed class EmailSmtpOptions
{
    public const string SectionName = "Email:Smtp";

    public string Host { get; set; } = string.Empty;

    public int Port { get; set; } = 587;

    public string? UserName { get; set; }

    public string? Password { get; set; }

    public SecureSocketOptions Security { get; set; } = SecureSocketOptions.StartTls;

    public bool AllowInsecureTransport { get; set; }
}

internal sealed class EmailSmtpOptionsValidator(IHostEnvironment environment) : IValidateOptions<EmailSmtpOptions>
{
    private static readonly string[] _loopbackHosts = ["localhost", "127.0.0.1", "::1", "[::1]"];

    public ValidateOptionsResult Validate(string? name, EmailSmtpOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        List<string> failures = [.. RelayFailures(options), .. TransportFailures(options)];

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    private static IEnumerable<string> RelayFailures(EmailSmtpOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.Host))
        {
            yield return $"'{EmailSmtpOptions.SectionName}:Host' is required.";
        }

        if (options.Port is < 1 or > 65535)
        {
            yield return $"'{EmailSmtpOptions.SectionName}:Port' must be between 1 and 65535.";
        }
    }

    private IEnumerable<string> TransportFailures(EmailSmtpOptions options)
    {
        if (IsDowngradable(options.Security) && !IsLoopback(options.Host) && !options.AllowInsecureTransport)
        {
            yield return
                $"'{EmailSmtpOptions.SectionName}:Security' is '{options.Security}', which permits sending in " +
                $"plaintext, and '{EmailSmtpOptions.SectionName}:Host' is not a loopback address. Use " +
                "'StartTls' or 'SslOnConnect', or, in Development, set " +
                $"'{EmailSmtpOptions.SectionName}:AllowInsecureTransport' to true to accept an unencrypted " +
                "transport deliberately.";
        }

        if (options.AllowInsecureTransport && !environment.IsDevelopment())
        {
            yield return
                $"'{EmailSmtpOptions.SectionName}:AllowInsecureTransport' is true in the " +
                $"'{environment.EnvironmentName}' environment; it is accepted in Development only. Reach " +
                "the relay over 'StartTls' or 'SslOnConnect' instead.";
        }
    }

    private static bool IsLoopback(string host) =>
        _loopbackHosts.Contains(host, StringComparer.OrdinalIgnoreCase);

    private static bool IsDowngradable(SecureSocketOptions security) => security is
        SecureSocketOptions.None or
        SecureSocketOptions.Auto or
        SecureSocketOptions.StartTlsWhenAvailable;
}
