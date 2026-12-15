using System.Globalization;
using AppTemplate.Application.Auth.Features.Accounts.Ports.AccountEmails;
using AppTemplate.Application.Core.Common.Localization;
using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Infrastructure.Auth.Features.Accounts.Configuration.Options;
using AppTemplate.Infrastructure.Core.Common.Templating;
using Microsoft.Extensions.Options;

namespace AppTemplate.Infrastructure.Auth.Features.Accounts.Adapters.Services;

internal sealed class AccountEmailFactory(
    IOptions<PasswordResetOptions> passwordResetOptions,
    IOptions<EmailChangeOptions> emailChangeOptions,
    ICurrentLanguage currentLanguage) : IAccountEmailFactory
{
    private static readonly EmailTemplate _registrationCodeTemplate = new(
        typeof(AccountEmailFactory).Assembly,
        "RegistrationCodeEmailTemplate");

    private static readonly EmailTemplate _passwordResetTemplate = new(
        typeof(AccountEmailFactory).Assembly,
        "PasswordResetEmailTemplate");

    private static readonly EmailTemplate _emailChangeTemplate = new(
        typeof(AccountEmailFactory).Assembly,
        "EmailChangeEmailTemplate");

    private static readonly EmailTemplate _alreadyRegisteredTemplate = new(
        typeof(AccountEmailFactory).Assembly,
        "AlreadyRegisteredEmailTemplate");

    private static readonly EmailTemplate _addressChangedTemplate = new(
        typeof(AccountEmailFactory).Assembly,
        "AddressChangedEmailTemplate");

    public EmailMessage CreateRegistrationCode(string code, string? language = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);

        return _registrationCodeTemplate.Render(
            language ?? currentLanguage.Tag,
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["Code"] = code,
            });
    }

    public EmailMessage CreatePasswordReset(string email, string token)
    {
        var page = passwordResetOptions.Value.ResetPasswordUrl
            ?? throw new InvalidOperationException(
                $"'{PasswordResetOptions.SectionName}:ResetPasswordUrl' is not configured.");

        return Render(_passwordResetTemplate, "ResetLink", page, email, token);
    }

    public EmailMessage CreateEmailChange(string newEmail, string token)
    {
        var page = emailChangeOptions.Value.ConfirmEmailChangeUrl
            ?? throw new InvalidOperationException(
                $"'{EmailChangeOptions.SectionName}:ConfirmEmailChangeUrl' is not configured.");

        return Render(_emailChangeTemplate, "ConfirmationLink", page, newEmail, token);
    }

    public EmailMessage CreateAlreadyRegistered(string email, string? language = null) =>
        _alreadyRegisteredTemplate.Render(
            language ?? currentLanguage.Tag,
            new Dictionary<string, string>(StringComparer.Ordinal));

    public EmailMessage CreateAddressChanged(DateTimeOffset changedAt) =>
        _addressChangedTemplate.Render(
            currentLanguage.Tag,
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["ChangedAt"] = changedAt.UtcDateTime.ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture),
            });

    private EmailMessage Render(EmailTemplate template, string linkPlaceholder, Uri page, string email, string token) =>
        template.Render(
            currentLanguage.Tag,
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [linkPlaceholder] = EmailLinkFactory.Create(page, email, token),
            });
}
