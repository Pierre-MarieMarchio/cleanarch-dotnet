namespace AppTemplate.Application.Auth.Features.Accounts.Ports.ReAuthentication;

public interface IReAuthenticationService
{
    Task<ReAuthenticationStatus> VerifyPasswordAsync(
        Guid userId,
        string password,
        CancellationToken cancellationToken = default);
}
