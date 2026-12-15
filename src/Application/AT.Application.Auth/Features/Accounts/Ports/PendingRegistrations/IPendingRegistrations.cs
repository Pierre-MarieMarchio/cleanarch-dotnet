namespace AppTemplate.Application.Auth.Features.Accounts.Ports.PendingRegistrations;

public interface IPendingRegistrations
{
    Task<RegistrationStartOutcome> StartAsync(
        string email,
        string password,
        CancellationToken cancellationToken = default);

    Task<RegistrationResendOutcome> ResendAsync(string registrationId, CancellationToken cancellationToken = default);

    Task<RegistrationVerificationOutcome> VerifyAsync(
        string registrationId,
        string code,
        CancellationToken cancellationToken = default);

    Task<int> DeleteForAddressAsync(string email, CancellationToken cancellationToken = default);

    Task<int> PurgeExpiredAsync(DateTimeOffset asOf, CancellationToken cancellationToken = default);
}
