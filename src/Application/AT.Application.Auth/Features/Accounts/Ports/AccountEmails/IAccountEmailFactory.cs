using AppTemplate.Application.Core.Common.Ports;

namespace AppTemplate.Application.Auth.Features.Accounts.Ports.AccountEmails;

public interface IAccountEmailFactory
{
    EmailMessage CreateConfirmation(string email, string token);

    EmailMessage CreatePasswordReset(string email, string token);

    EmailMessage CreateEmailChange(string newEmail, string token);

    EmailMessage CreateAlreadyRegistered(string email);

    EmailMessage CreateAddressChanged(DateTimeOffset changedAt);
}
