using System.Buffers.Text;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using AppTemplate.Application.Auth.Features.Accounts.Ports.Accounts;
using AppTemplate.Application.Auth.Features.Accounts.Ports.ReAuthentication;
using AppTemplate.Application.Auth.Features.TwoFactor.Ports.TwoFactor;
using AppTemplate.Infrastructure.Auth.Common.Identity;
using AppTemplate.Infrastructure.Auth.Features.TwoFactor.Configuration.Options;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace AppTemplate.Infrastructure.Auth.Features.TwoFactor.Adapters.Services;

internal sealed class TwoFactorService(
    UserManager<AppUser> userManager,
    IAppUserDirectory directory,
    SecondFactorVerifier secondFactor,
    TimeProvider timeProvider,
    IOptions<TwoFactorOptions> options) : ITwoFactorService
{
    private const string _loginProvider = "TwoFactorChallenge";
    private const string _tokenName = "PendingLogin";

    private const int _secretSizeInBytes = 32;

    public async Task<TwoFactorSetupOutcome> BeginSetupAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var user = await directory.FindByIdAsync(userId, cancellationToken);

        if (user is null)
        {
            return TwoFactorSetupOutcome.NoSuchAccount;
        }

        if (await userManager.GetTwoFactorEnabledAsync(user))
        {
            return TwoFactorSetupOutcome.AlreadyEnabled;
        }

        string? key = await userManager.GetAuthenticatorKeyAsync(user);

        if (string.IsNullOrEmpty(key))
        {
            var provisioned = await userManager.ResetAuthenticatorKeyAsync(user);

            if (!provisioned.Succeeded)
            {
                return TwoFactorSetupOutcome.Rejected;
            }

            key = await userManager.GetAuthenticatorKeyAsync(user);
        }

        return TwoFactorSetupOutcome.Started(key!, BuildAuthenticatorUri(user.Email ?? string.Empty, key!));
    }

    public async Task<TwoFactorConfirmationOutcome> ConfirmSetupAsync(
        Guid userId,
        string code,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(code);
        cancellationToken.ThrowIfCancellationRequested();

        var user = await directory.FindByIdAsync(userId, cancellationToken);

        if (user is null)
        {
            return TwoFactorConfirmationOutcome.NoSuchAccount;
        }

        if (await userManager.GetTwoFactorEnabledAsync(user))
        {
            return TwoFactorConfirmationOutcome.AlreadyEnabled;
        }

        if (!await secondFactor.TrySpendAuthenticatorCodeAsync(user, code))
        {
            return TwoFactorConfirmationOutcome.InvalidCode;
        }

        var recoveryCodes = await userManager.GenerateNewTwoFactorRecoveryCodesAsync(
            user,
            options.Value.RecoveryCodeCount);

        if (recoveryCodes is null)
        {
            return TwoFactorConfirmationOutcome.Rejected;
        }

        var enabled = await userManager.SetTwoFactorEnabledAsync(user, true);

        if (!enabled.Succeeded)
        {
            return TwoFactorConfirmationOutcome.Rejected;
        }

        return TwoFactorConfirmationOutcome.Confirmed([.. recoveryCodes]);
    }

    public async Task<ReAuthenticationStatus> VerifyCodeAsync(
        Guid userId,
        string code,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNullOrWhiteSpace(code);
        cancellationToken.ThrowIfCancellationRequested();

        var user = await directory.FindByIdAsync(userId, cancellationToken);

        if (user is null || !await userManager.GetTwoFactorEnabledAsync(user))
        {
            return ReAuthenticationStatus.Refused;
        }

        if (await userManager.IsLockedOutAsync(user))
        {
            return ReAuthenticationStatus.AlreadyLockedOut;
        }

        return await secondFactor.VerifyAsync(user, code) switch
        {
            SecondFactorVerifier.Verdict.AuthenticatorCode or SecondFactorVerifier.Verdict.RecoveryCode =>
                ReAuthenticationStatus.Verified,
            SecondFactorVerifier.Verdict.LockedOut => ReAuthenticationStatus.LockedOut,
            _ => ReAuthenticationStatus.Refused,
        };
    }

    public async Task<TwoFactorDisableStatus> DisableAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var user = await directory.FindByIdAsync(userId, cancellationToken);

        if (user is null)
        {
            return TwoFactorDisableStatus.NoSuchAccount;
        }

        return await TurnOffAsync(user)
            ? TwoFactorDisableStatus.Disabled
            : TwoFactorDisableStatus.Rejected;
    }

    private async Task<bool> TurnOffAsync(AppUser user)
    {
        var disabled = await userManager.SetTwoFactorEnabledAsync(user, false);

        if (!disabled.Succeeded)
        {
            return false;
        }

        await userManager.ResetAuthenticatorKeyAsync(user);

        return true;
    }

    public async Task<IssuedTwoFactorChallenge> IssueChallengeAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var user = await directory.FindByIdAsync(userId, cancellationToken)
            ?? throw new InvalidOperationException($"No account with id '{userId}' exists.");

        string secret = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(_secretSizeInBytes));
        var expiresAt = timeProvider.GetUtcNow().Add(options.Value.ChallengeLifetime);

        await userManager.SetAuthenticationTokenAsync(
            user,
            _loginProvider,
            _tokenName,
            Encode(expiresAt, ComputeHash(secret)));

        return new IssuedTwoFactorChallenge($"{userId:N}.{secret}", expiresAt);
    }

    public async Task<TwoFactorRedemptionOutcome> RedeemChallengeAsync(
        string challengeToken,
        string code,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(challengeToken);
        ArgumentNullException.ThrowIfNull(code);
        cancellationToken.ThrowIfCancellationRequested();

        var user = await FindChallengedUserAsync(challengeToken, cancellationToken);

        if (user is null)
        {
            return TwoFactorRedemptionOutcome.InvalidChallenge;
        }

        var account = ToAccountIdentity(user);

        return await secondFactor.VerifyAsync(user, code) switch
        {
            SecondFactorVerifier.Verdict.LockedOut => TwoFactorRedemptionOutcome.LockedOut(account),
            SecondFactorVerifier.Verdict.Refused => TwoFactorRedemptionOutcome.InvalidCode(account),
            var verdict => await ConsumeChallengeAsync(user, account, verdict),
        };
    }

    private async Task<TwoFactorRedemptionOutcome> ConsumeChallengeAsync(
        AppUser user,
        AccountIdentity account,
        SecondFactorVerifier.Verdict verdict)
    {
        await userManager.RemoveAuthenticationTokenAsync(user, _loginProvider, _tokenName);

        return TwoFactorRedemptionOutcome.Verified(
            account,
            usedRecoveryCode: verdict is SecondFactorVerifier.Verdict.RecoveryCode);
    }

    private async Task<AppUser?> FindChallengedUserAsync(string challengeToken, CancellationToken cancellationToken)
    {
        if (!TryParse(challengeToken, out var userId, out string presentedSecret))
        {
            return null;
        }

        var user = await directory.FindByIdAsync(userId, cancellationToken);

        if (user is null)
        {
            return null;
        }

        string? stored = await userManager.GetAuthenticationTokenAsync(user, _loginProvider, _tokenName);

        return stored is not null
            && TryDecode(stored, out var expiresAt, out byte[] expectedHash)
            && timeProvider.GetUtcNow() < expiresAt
            && CryptographicOperations.FixedTimeEquals(ComputeHash(presentedSecret), expectedHash)
                ? user
                : null;
    }

    private static AccountIdentity ToAccountIdentity(AppUser user) =>
        new(user.Id, user.Email ?? string.Empty, user.TwoFactorEnabled);

    private static bool TryParse(string challengeToken, out Guid userId, out string secret)
    {
        int separator = challengeToken.IndexOf('.', StringComparison.Ordinal);

        if (separator < 0
            || !Guid.TryParseExact(challengeToken[..separator], "N", out userId))
        {
            userId = Guid.Empty;
            secret = string.Empty;
            return false;
        }

        secret = challengeToken[(separator + 1)..];
        return secret.Length > 0;
    }

    private static string Encode(DateTimeOffset expiresAt, byte[] hash) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"{expiresAt.ToUnixTimeSeconds()}:{Base64Url.EncodeToString(hash)}");

    private static bool TryDecode(string stored, out DateTimeOffset expiresAt, out byte[] hash)
    {
        expiresAt = default;
        hash = [];

        string[] parts = stored.Split(':');

        if (parts.Length != 2
            || !long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out long unixSeconds)
            || !Base64Url.IsValid(parts[1]))
        {
            return false;
        }

        expiresAt = DateTimeOffset.FromUnixTimeSeconds(unixSeconds);
        hash = Base64Url.DecodeFromChars(parts[1]);
        return true;
    }

    private static byte[] ComputeHash(string secret) => SHA256.HashData(Encoding.UTF8.GetBytes(secret));

    private string BuildAuthenticatorUri(string email, string sharedKey)
    {
        string issuer = Uri.EscapeDataString(options.Value.Issuer);
        string label = Uri.EscapeDataString($"{options.Value.Issuer}:{email}");

        return $"otpauth://totp/{label}?secret={sharedKey}&issuer={issuer}&digits=6";
    }
}
