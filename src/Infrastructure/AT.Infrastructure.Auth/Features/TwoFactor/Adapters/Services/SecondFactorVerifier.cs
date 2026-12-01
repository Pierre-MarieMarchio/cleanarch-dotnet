using System.Buffers.Text;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using AppTemplate.Infrastructure.Auth.Features.Accounts.Adapters.Directories;
using AppTemplate.Infrastructure.Auth.Features.Accounts.Rows.Models;
using Microsoft.AspNetCore.Identity;

namespace AppTemplate.Infrastructure.Auth.Features.TwoFactor.Adapters.Services;

internal sealed class SecondFactorVerifier(
    UserManager<AppUser> userManager,
    IAppUserDirectory directory,
    TimeProvider timeProvider)
{
    private const string _loginProvider = "TwoFactor";
    private const string _spentCodesName = "SpentAuthenticatorCodes";
    private const char _entrySeparator = ';';
    private const char _fieldSeparator = ':';

    private const int _identityTimeStepSeconds = 30;
    private const int _identityTimeStepsAcceptedOnEitherSide = 2;

    private const int _failureCountAttempts = 3;

    private static readonly TimeSpan _acceptanceWindow =
        TimeSpan.FromSeconds(_identityTimeStepSeconds * ((2 * _identityTimeStepsAcceptedOnEitherSide) + 1));

    public enum Verdict
    {
        Refused,

        AuthenticatorCode,

        RecoveryCode,

        LockedOut,
    }

    public async Task<Verdict> VerifyAsync(AppUser user, string code)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(code);

        if (await userManager.IsLockedOutAsync(user))
        {
            return Verdict.LockedOut;
        }

        if (await TrySpendAuthenticatorCodeAsync(user, code))
        {
            return await AcceptedAsync(user, Verdict.AuthenticatorCode);
        }

        if ((await userManager.RedeemTwoFactorRecoveryCodeAsync(user, code)).Succeeded)
        {
            return await AcceptedAsync(user, Verdict.RecoveryCode);
        }

        return await CountFailureAsync(user);
    }

    public async Task<bool> TrySpendAuthenticatorCodeAsync(AppUser user, string code)
    {
        ArgumentNullException.ThrowIfNull(user);

        if (Fingerprint(code) is not { } fingerprint
            || !await userManager.VerifyTwoFactorTokenAsync(user, TokenOptions.DefaultAuthenticatorProvider, code))
        {
            return false;
        }

        var now = timeProvider.GetUtcNow();
        var live = (await SpentCodesAsync(user)).Where(spent => spent.ExpiresAt > now).ToList();

        if (live.Exists(spent => spent.Fingerprint == fingerprint))
        {
            return false;
        }

        live.Add(new SpentCode(fingerprint, now + _acceptanceWindow));

        return await WriteAsync(user, live);
    }

    private async Task<List<SpentCode>> SpentCodesAsync(AppUser user)
    {
        string? stored = await userManager.GetAuthenticationTokenAsync(user, _loginProvider, _spentCodesName);

        return string.IsNullOrEmpty(stored)
            ? []
            : [.. stored.Split(_entrySeparator).Select(SpentCode.Parse).OfType<SpentCode>()];
    }

    private async Task<bool> WriteAsync(AppUser user, List<SpentCode> spentCodes)
    {
        var written = await userManager.SetAuthenticationTokenAsync(
            user,
            _loginProvider,
            _spentCodesName,
            string.Join(_entrySeparator, spentCodes));

        if (!written.Succeeded)
        {
            await directory.DiscardPendingChangesAsync(user);
        }

        return written.Succeeded;
    }

    private async Task<Verdict> AcceptedAsync(AppUser user, Verdict verdict)
    {
        await userManager.ResetAccessFailedCountAsync(user);

        return verdict;
    }

    private async Task<Verdict> CountFailureAsync(AppUser user)
    {
        for (int attempt = 0; attempt < _failureCountAttempts; attempt++)
        {
            if (!IsLostRace(await userManager.AccessFailedAsync(user)))
            {
                return await userManager.IsLockedOutAsync(user) ? Verdict.LockedOut : Verdict.Refused;
            }

            if (!await directory.DiscardPendingChangesAsync(user))
            {
                return Verdict.Refused;
            }

            if (await userManager.IsLockedOutAsync(user))
            {
                return Verdict.LockedOut;
            }
        }

        return Verdict.Refused;
    }

    private static bool IsLostRace(IdentityResult result) =>
        result.Errors.Any(error => error.Code == nameof(IdentityErrorDescriber.ConcurrencyFailure));

    private static string? Fingerprint(string code) =>
        int.TryParse(code, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value)
            ? Base64Url.EncodeToString(SHA256.HashData(Encoding.UTF8.GetBytes(value.ToString(CultureInfo.InvariantCulture))))
            : null;

    private sealed record SpentCode(string Fingerprint, DateTimeOffset ExpiresAt)
    {
        public static SpentCode? Parse(string entry)
        {
            string[] fields = entry.Split(_fieldSeparator);

            return fields.Length == 2
                && long.TryParse(fields[0], NumberStyles.None, CultureInfo.InvariantCulture, out long unixSeconds)
                    ? new SpentCode(fields[1], DateTimeOffset.FromUnixTimeSeconds(unixSeconds))
                    : null;
        }

        public override string ToString() =>
            string.Create(CultureInfo.InvariantCulture, $"{ExpiresAt.ToUnixTimeSeconds()}{_fieldSeparator}{Fingerprint}");
    }
}
