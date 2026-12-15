namespace AppTemplate.Application.Auth.Features.Accounts.Ports.PendingRegistrations;

public enum RegistrationStartStatus
{
    Rejected,

    CodeIssued,

    AddressTaken,

    Withheld,
}
