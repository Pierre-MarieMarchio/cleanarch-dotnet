using AppTemplate.Application.Core.Common.Ports;

namespace AppTemplate.Application.Auth.Features.Accounts.Ports.AccountEmails;

public interface IAccountEmailFactory
{
    Task<EmailMessage> CreateConfirmationAsync(
        string email,
        string token,
        CancellationToken cancellationToken = default);

    Task<EmailMessage> CreatePasswordResetAsync(
        string email,
        string token,
        CancellationToken cancellationToken = default);

    Task<EmailMessage> CreateEmailChangeAsync(
        string newEmail,
        string token,
        CancellationToken cancellationToken = default);

    Task<EmailMessage> CreateAlreadyRegisteredAsync(string email, CancellationToken cancellationToken = default);
}
