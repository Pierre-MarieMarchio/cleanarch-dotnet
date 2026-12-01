using AppTemplate.Application.Auth.Features.Accounts.Ports.AccountEmails;
using AppTemplate.Application.Core.Common.Localization;
using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Infrastructure.Auth.Features.Accounts.Configuration.Options;
using AppTemplate.Infrastructure.Core.Common.Templating;
using Microsoft.Extensions.Options;

namespace AppTemplate.Infrastructure.Auth.Features.Accounts.Adapters.Services;

internal sealed class AccountEmailFactory(
    IOptions<EmailConfirmationOptions> confirmationOptions,
    IOptions<PasswordResetOptions> passwordResetOptions,
    IOptions<EmailChangeOptions> emailChangeOptions,
    ICurrentLanguage currentLanguage) : IAccountEmailFactory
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

    public Task<EmailMessage> CreateConfirmationAsync(
        string email,
        string token,
        CancellationToken cancellationToken = default)
    {
        var page = confirmationOptions.Value.ConfirmEmailUrl
            ?? throw new InvalidOperationException(
                $"'{EmailConfirmationOptions.SectionName}:ConfirmEmailUrl' is not configured.");

        return RenderAsync(_confirmationTemplate, "ConfirmationLink", page, email, token, cancellationToken);
    }

    public Task<EmailMessage> CreatePasswordResetAsync(
        string email,
        string token,
        CancellationToken cancellationToken = default)
    {
        var page = passwordResetOptions.Value.ResetPasswordUrl
            ?? throw new InvalidOperationException(
                $"'{PasswordResetOptions.SectionName}:ResetPasswordUrl' is not configured.");

        return RenderAsync(_passwordResetTemplate, "ResetLink", page, email, token, cancellationToken);
    }

    public Task<EmailMessage> CreateEmailChangeAsync(
        string newEmail,
        string token,
        CancellationToken cancellationToken = default)
    {
        var page = emailChangeOptions.Value.ConfirmEmailChangeUrl
            ?? throw new InvalidOperationException(
                $"'{EmailChangeOptions.SectionName}:ConfirmEmailChangeUrl' is not configured.");

        return RenderAsync(_emailChangeTemplate, "ConfirmationLink", page, newEmail, token, cancellationToken);
    }

    public Task<EmailMessage> CreateAlreadyRegisteredAsync(string email, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        return Task.FromResult(_alreadyRegisteredTemplate.Render(
            currentLanguage.Tag,
            new Dictionary<string, string>(StringComparer.Ordinal)));
    }

    private Task<EmailMessage> RenderAsync(
        EmailTemplate template,
        string linkPlaceholder,
        Uri page,
        string email,
        string token,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        return Task.FromResult(template.Render(
            currentLanguage.Tag,
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [linkPlaceholder] = EmailLinkFactory.Create(page, email, token),
            }));
    }
}
