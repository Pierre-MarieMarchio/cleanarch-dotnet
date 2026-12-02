namespace AppTemplate.Application.Auth.Features.Accounts.Ports.ReAuthentication;

public enum ReAuthenticationStatus
{
    Refused,

    Verified,

    LockedOut,

    AlreadyLockedOut,
}
