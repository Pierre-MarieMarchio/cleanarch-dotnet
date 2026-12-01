namespace AppTemplate.Application.Auth.Features.Accounts.Ports.AccountEmails;

public interface IAccountEmailFactory
{
    AccountEmail CreateConfirmation(string email, string token);

    AccountEmail CreatePasswordReset(string email, string token);

    AccountEmail CreateEmailChange(string newEmail, string token);

    AccountEmail CreateAlreadyRegistered(string email);
}
