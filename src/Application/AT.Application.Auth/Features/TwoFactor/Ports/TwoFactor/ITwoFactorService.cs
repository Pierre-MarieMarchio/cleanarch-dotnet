using AppTemplate.Application.Auth.Features.Accounts.Ports.ReAuthentication;

namespace AppTemplate.Application.Auth.Features.TwoFactor.Ports.TwoFactor;

public interface ITwoFactorService
{
    Task<TwoFactorSetupOutcome> BeginSetupAsync(Guid userId, CancellationToken cancellationToken = default);

    Task<TwoFactorConfirmationOutcome> ConfirmSetupAsync(
        Guid userId,
        string code,
        CancellationToken cancellationToken = default);

    Task<ReAuthenticationStatus> VerifyCodeAsync(
        Guid userId,
        string code,
        CancellationToken cancellationToken = default);

    Task<TwoFactorDisableStatus> DisableAsync(Guid userId, CancellationToken cancellationToken = default);

    Task<IssuedTwoFactorChallenge> IssueChallengeAsync(Guid userId, CancellationToken cancellationToken = default);

    Task<TwoFactorRedemptionOutcome> RedeemChallengeAsync(
        string challengeToken,
        string code,
        CancellationToken cancellationToken = default);
}
