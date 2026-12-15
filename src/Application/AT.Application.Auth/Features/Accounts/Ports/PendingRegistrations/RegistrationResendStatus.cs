namespace AppTemplate.Application.Auth.Features.Accounts.Ports.PendingRegistrations;

public enum RegistrationResendStatus
{
    Refused,

    CodeIssued,

    AddressTaken,

    Withheld,
}
