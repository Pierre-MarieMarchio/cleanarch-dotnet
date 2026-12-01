namespace AppTemplate.Application.Auth.Features.Accounts.Ports.EmailTokens;

public enum EmailChangeRequestStatus
{
    NoSuchAccount,

    Requested,

    AddressAlreadyRegistered,
}
