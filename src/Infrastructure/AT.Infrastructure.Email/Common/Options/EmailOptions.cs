using Microsoft.Extensions.Options;
using MimeKit;

namespace AppTemplate.Infrastructure.Email.Common.Options;

public sealed class EmailOptions
{
    public const string SectionName = "Email";

    public string FromAddress { get; set; } = string.Empty;

    public string FromName { get; set; } = string.Empty;
}

internal sealed class EmailOptionsValidator : IValidateOptions<EmailOptions>
{
    public ValidateOptionsResult Validate(string? name, EmailOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (string.IsNullOrWhiteSpace(options.FromAddress))
        {
            return ValidateOptionsResult.Fail($"'{EmailOptions.SectionName}:FromAddress' is required.");
        }

        return MailboxAddress.TryParse(options.FromAddress, out _)
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail($"'{EmailOptions.SectionName}:FromAddress' is not a valid email address.");
    }
}
