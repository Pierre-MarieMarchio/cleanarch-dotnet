using AppTemplate.Application.Auth.Features.Accounts.Ports.AccountEmails;
using AppTemplate.Application.Core.Common.Localization;
using AppTemplate.Infrastructure.Auth.Features.Accounts.Configuration.Options;
using AppTemplate.Infrastructure.Core.Common.Templating;
using Microsoft.Extensions.Options;

namespace AppTemplate.Infrastructure.Auth.Features.Accounts.Adapters.Services;

internal sealed class AccountEmailFactory(
    IOptions<EmailConfirmationOptions> confirmationOptions,
    IOptions<PasswordResetOptions> passwordResetOptions,
    IOptions<EmailChangeOptions> emailChangeOptions) : IAccountEmailFactory
{
    private static readonly EmailTemplate _confirmationTemplate = new(
        typeof(AccountEmailFactory).Assembly,
        "RegisterEmailTemplate");

    private static readonly EmailTemplate _passwordResetTemplate = new(
        typeof(AccountEmailFactory).Assembly,
        "PasswordResetEmailTemplate");

    private static readonly EmailTemplate _emailChangeTemplate = new(
        typeof(AccountEmailFactory).Assembly,
        "EmailChangeEmailTemplate");

    private static readonly EmailTemplate _alreadyRegisteredTemplate = new(
        typeof(AccountEmailFactory).Assembly,
        "AlreadyRegisteredEmailTemplate");

    public AccountEmail CreateConfirmation(string email, string token)
    {
        var page = confirmationOptions.Value.ConfirmEmailUrl
            ?? throw new InvalidOperationException(
                $"'{EmailConfirmationOptions.SectionName}:ConfirmEmailUrl' is not configured.");

        return Render(_confirmationTemplate, "ConfirmationLink", page, email, token);
    }

    public AccountEmail CreatePasswordReset(string email, string token)
    {
        var page = passwordResetOptions.Value.ResetPasswordUrl
            ?? throw new InvalidOperationException(
                $"'{PasswordResetOptions.SectionName}:ResetPasswordUrl' is not configured.");

        return Render(_passwordResetTemplate, "ResetLink", page, email, token);
    }

    public AccountEmail CreateEmailChange(string newEmail, string token)
    {
        var page = emailChangeOptions.Value.ConfirmEmailChangeUrl
            ?? throw new InvalidOperationException(
                $"'{EmailChangeOptions.SectionName}:ConfirmEmailChangeUrl' is not configured.");

        return Render(_emailChangeTemplate, "ConfirmationLink", page, newEmail, token);
    }

    public AccountEmail CreateAlreadyRegistered(string email)
    {
        var rendered = _alreadyRegisteredTemplate.Render(
            CurrentLanguage.Current,
            new Dictionary<string, string>(StringComparer.Ordinal));

        return new AccountEmail(rendered.Subject, rendered.Body);
    }

    private static AccountEmail Render(
        EmailTemplate template,
        string linkPlaceholder,
        Uri page,
        string email,
        string token)
    {
        var rendered = template.Render(
            CurrentLanguage.Current,
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [linkPlaceholder] = EmailLinkFactory.Create(page, email, token),
            });

        return new AccountEmail(rendered.Subject, rendered.Body);
    }
}
