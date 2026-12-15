using System.Buffers.Text;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using AppTemplate.Application.Auth.Features.Accounts.Ports.PendingRegistrations;
using AppTemplate.Application.Core.Common.Localization;
using AppTemplate.Infrastructure.Auth.Common.Identity;
using AppTemplate.Infrastructure.Auth.Features.Accounts.Access.Tables;
using AppTemplate.Infrastructure.Auth.Features.Accounts.Configuration.Options;
using AppTemplate.Infrastructure.Auth.Features.Accounts.Rows.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace AppTemplate.Infrastructure.Auth.Features.Accounts.Adapters.Services;

internal sealed class PendingRegistrationsService(
    IPendingRegistrationTable table,
    UserManager<AppUser> userManager,
    ICurrentLanguage currentLanguage,
    TimeProvider timeProvider,
    IOptions<RegistrationOptions> options) : IPendingRegistrations
{
    internal const int CodeLength = 8;

    private const int _secretSizeInBytes = 16;

    private const int _codeUpperBound = 100_000_000;

    private static readonly TimeSpan _hour = TimeSpan.FromHours(1);

    private static readonly TimeSpan _day = TimeSpan.FromDays(1);

    public async Task<RegistrationStartOutcome> StartAsync(
        string email,
        string password,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(email);
        ArgumentNullException.ThrowIfNull(password);
        cancellationToken.ThrowIfCancellationRequested();

        var refusals = await SubmittedValuesVerifier.RefusalsAsync(
            userManager,
            new AppUser { UserName = email, Email = email },
            password);

        if (refusals.Count > 0)
        {
            var (emailRejection, passwordRejection) = SubmittedValuesVerifier.Describe(refusals);

            return RegistrationStartOutcome.Rejected(emailRejection, passwordRejection);
        }

        string passwordHash = userManager.PasswordHasher.HashPassword(new AppUser(), password);
        var holder = await userManager.FindByEmailAsync(email);
        bool addressTaken = holder is { EmailConfirmed: true };
        string normalizedEmail = userManager.NormalizeEmail(email);
        var now = timeProvider.GetUtcNow();
        var settings = options.Value;

        var (id, secret) = NewIdentity();
        string registrationId = Format(id, secret);
        string code = NewCode();

        if (await IssuedCodesExceedAsync(normalizedEmail, now, alreadyIssued: 0, cancellationToken))
        {
            return RegistrationStartOutcome.Withheld(registrationId, holder?.Id);
        }

        await table.AddAsync(
            new PendingRegistrationRecord
            {
                Id = id,
                SecretHash = Base64Url.EncodeToString(SHA256.HashData(secret)),
                CodeHash = ComputeCodeHash(secret, code),
                Email = email,
                NormalizedEmail = normalizedEmail,
                PasswordHash = addressTaken ? null : passwordHash,
                Language = currentLanguage.Tag,
                IsDecoy = addressTaken,
                CreatedAt = now,
                CodeIssuedAt = now,
                CodeExpiresAt = now.Add(settings.CodeLifetime),
                ExpiresAt = now.Add(settings.AttemptLifetime),
            },
            cancellationToken);

        if (await IssuedCodesExceedAsync(normalizedEmail, now, alreadyIssued: 1, cancellationToken))
        {
            await table.DeleteAsync(id, cancellationToken);

            return RegistrationStartOutcome.Withheld(registrationId, holder?.Id);
        }

        return addressTaken
            ? RegistrationStartOutcome.AddressTaken(registrationId)
            : RegistrationStartOutcome.CodeIssued(registrationId, code);
    }

    public async Task<RegistrationResendOutcome> ResendAsync(
        string registrationId,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (await FindPresentedAsync(registrationId, cancellationToken) is not { } presented)
        {
            return RegistrationResendOutcome.Refused;
        }

        var (registration, secret) = presented;

        var now = timeProvider.GetUtcNow();
        var settings = options.Value;

        if (registration.ExpiresAt <= now
            || registration.Resends >= settings.MaxResends
            || registration.FailedAttempts >= settings.MaxFailedAttempts)
        {
            return RegistrationResendOutcome.Refused;
        }

        if (await IssuedCodesExceedAsync(registration.NormalizedEmail, now, alreadyIssued: 0, cancellationToken))
        {
            return await WithheldAsync(registration);
        }

        string code = NewCode();
        string codeHash = ComputeCodeHash(secret, code);
        var codeExpiresAt = Earliest(now.Add(settings.CodeLifetime), registration.ExpiresAt);

        bool reissued = await table.TryReissueCodeAsync(
            registration.Id,
            registration.CodeHash,
            new RegistrationCodeGrant(codeHash, now, codeExpiresAt),
            settings.MaxResends,
            settings.MaxFailedAttempts,
            cancellationToken);

        if (!reissued)
        {
            return RegistrationResendOutcome.Refused;
        }

        if (await IssuedCodesExceedAsync(registration.NormalizedEmail, now, alreadyIssued: 1, cancellationToken))
        {
            await table.WithdrawCodeAsync(registration.Id, codeHash, now, cancellationToken);

            return await WithheldAsync(registration);
        }

        return registration.IsDecoy
            ? RegistrationResendOutcome.AddressTaken(registration.Email, registration.Language)
            : RegistrationResendOutcome.CodeIssued(registration.Email, registration.Language, code);
    }

    public async Task<RegistrationVerificationOutcome> VerifyAsync(
        string registrationId,
        string code,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(code);
        cancellationToken.ThrowIfCancellationRequested();

        if (await FindPresentedAsync(registrationId, cancellationToken) is not { } presented)
        {
            return RegistrationVerificationOutcome.Invalid;
        }

        var (registration, secret) = presented;

        bool spent = await table.TrySpendAttemptAsync(
            registration.Id,
            registration.CodeHash,
            timeProvider.GetUtcNow(),
            options.Value.MaxFailedAttempts,
            cancellationToken);

        if (!spent)
        {
            return RegistrationVerificationOutcome.Invalid;
        }

        bool matches = CryptographicOperations.FixedTimeEquals(
            HashCodeBytes(secret, code),
            Base64Url.DecodeFromChars(registration.CodeHash));

        return matches && registration is { IsDecoy: false, PasswordHash: { } passwordHash }
            ? RegistrationVerificationOutcome.Accepted(registration.Email, passwordHash, registration.Language)
            : RegistrationVerificationOutcome.Invalid;
    }

    public async Task<int> DeleteForAddressAsync(string email, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(email);

        return await table.DeleteForAddressAsync(userManager.NormalizeEmail(email), cancellationToken);
    }

    public async Task<int> PurgeExpiredAsync(DateTimeOffset asOf, CancellationToken cancellationToken = default) =>
        await table.DeleteExpiredAsync(asOf, lastCodeOutOfDailyBudgetBy: asOf - _day, cancellationToken);

    internal static bool TryParse(string? registrationId, out Guid id, out byte[] secret)
    {
        id = Guid.Empty;
        secret = [];

        if (string.IsNullOrEmpty(registrationId))
        {
            return false;
        }

        int separator = registrationId.IndexOf('.', StringComparison.Ordinal);

        if (separator < 0
            || !Guid.TryParseExact(registrationId[..separator], "N", out id)
            || !Base64Url.IsValid(registrationId.AsSpan(separator + 1), out int decodedLength)
            || decodedLength != _secretSizeInBytes)
        {
            id = Guid.Empty;
            return false;
        }

        secret = Base64Url.DecodeFromChars(registrationId.AsSpan(separator + 1));
        return true;
    }

    internal static string ComputeCodeHash(byte[] secret, string code) =>
        Base64Url.EncodeToString(HashCodeBytes(secret, code));

    private async Task<(PendingRegistrationRecord Registration, byte[] Secret)?> FindPresentedAsync(
        string registrationId,
        CancellationToken cancellationToken)
    {
        if (!TryParse(registrationId, out var id, out byte[] secret))
        {
            return null;
        }

        var registration = await table.FindAsync(id, cancellationToken);

        return registration is not null
            && CryptographicOperations.FixedTimeEquals(
                SHA256.HashData(secret),
                Base64Url.DecodeFromChars(registration.SecretHash))
                ? (registration, secret)
                : null;
    }

    private async Task<RegistrationResendOutcome> WithheldAsync(PendingRegistrationRecord registration) =>
        RegistrationResendOutcome.Withheld((await userManager.FindByEmailAsync(registration.Email))?.Id);

    private async Task<bool> IssuedCodesExceedAsync(
        string normalizedEmail,
        DateTimeOffset now,
        int alreadyIssued,
        CancellationToken cancellationToken)
    {
        var settings = options.Value;

        return await table.CountCodesIssuedSinceAsync(normalizedEmail, now - _hour, cancellationToken)
                + 1 - alreadyIssued > settings.MaxCodesPerHour
            || await table.CountCodesIssuedSinceAsync(normalizedEmail, now - _day, cancellationToken)
                + 1 - alreadyIssued > settings.MaxCodesPerDay;
    }

    private static (Guid Id, byte[] Secret) NewIdentity() =>
        (Guid.CreateVersion7(), RandomNumberGenerator.GetBytes(_secretSizeInBytes));

    private static string Format(Guid id, byte[] secret) =>
        string.Create(CultureInfo.InvariantCulture, $"{id:N}.{Base64Url.EncodeToString(secret)}");

    private static string NewCode() =>
        RandomNumberGenerator.GetInt32(_codeUpperBound).ToString($"D{CodeLength}", CultureInfo.InvariantCulture);

    private static byte[] HashCodeBytes(byte[] secret, string code) =>
        HMACSHA256.HashData(secret, Encoding.UTF8.GetBytes(code));

    private static DateTimeOffset Earliest(DateTimeOffset first, DateTimeOffset second) =>
        first <= second ? first : second;
}
