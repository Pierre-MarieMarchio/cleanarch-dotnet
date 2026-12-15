using System.Security.Cryptography;
using AppTemplate.Application.Auth.Features.Accounts.Ports.Accounts;
using AppTemplate.Application.Auth.Features.Accounts.Ports.PendingRegistrations;
using AppTemplate.Infrastructure.Auth.Common.Identity;
using Microsoft.AspNetCore.Identity;

namespace AppTemplate.Infrastructure.Auth.Features.Accounts.Adapters.Services;

internal sealed class AccountsService(
    UserManager<AppUser> userManager,
    SignInManager<AppUser> signInManager,
    IAppUserDirectory directory,
    IConfirmedAccountEnrolment enrolment,
    IPendingRegistrations pendingRegistrations,
    TimeProvider timeProvider) : IAccountsService
{
    private static string? _decoyPasswordHash;

    private string DecoyPasswordHash => LazyInitializer.EnsureInitialized(
        ref _decoyPasswordHash,
        () => userManager.PasswordHasher.HashPassword(
            new AppUser(),
            Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))));

    public async Task<AccountCreationOutcome> CreateConfirmedAsync(
        string email,
        string passwordHash,
        string language,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(email);
        ArgumentException.ThrowIfNullOrWhiteSpace(passwordHash);
        ArgumentNullException.ThrowIfNull(language);

        var enrolled = await enrolment.EnrolAsync(
            () => new AppUser
            {
                UserName = email,
                Email = email,
                EmailConfirmed = true,
                PasswordHash = passwordHash,
                CreatedAt = timeProvider.GetUtcNow(),
                Language = language,
            },
            async _ =>
            {
                await pendingRegistrations.DeleteForAddressAsync(email, cancellationToken);

                return true;
            },
            cancellationToken);

        return ToCreationOutcome(enrolled);
    }

    public async Task<CredentialCheckOutcome> VerifyCredentialAsync(
        string email,
        string password,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(email);
        cancellationToken.ThrowIfCancellationRequested();

        var user = await userManager.FindByEmailAsync(email);

        if (user is null)
        {
            SpendADecoyKeyDerivation(new AppUser(), password);

            return CredentialCheckOutcome.Refused(CredentialCheckStatus.NoSuchAccount);
        }

        var result = await signInManager.CheckPasswordSignInAsync(user, password, lockoutOnFailure: true);
        var identity = new AccountIdentity(
            user.Id,
            user.Email ?? string.Empty,
            user.TwoFactorEnabled);

        if (result.Succeeded)
        {
            return CredentialCheckOutcome.Verified(identity);
        }

        var outcome = result switch
        {
            { IsLockedOut: true } => CredentialCheckStatus.LockedOut,
            { IsNotAllowed: true } => CredentialCheckStatus.EmailNotConfirmed,
            _ => CredentialCheckStatus.IncorrectPassword,
        };

        if (IdentityDerivedNoKey(outcome, user))
        {
            SpendADecoyKeyDerivation(user, password);
        }

        return CredentialCheckOutcome.Refused(outcome, identity);
    }

    public async Task<bool> CanSignInAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var user = await directory.FindByIdAsync(userId, cancellationToken);

        if (user is null)
        {
            return false;
        }

        return !await userManager.IsLockedOutAsync(user) && await signInManager.CanSignInAsync(user);
    }

    public async Task<PasswordChangeOutcome> ChangePasswordAsync(
        Guid userId,
        string currentPassword,
        string newPassword,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var user = await directory.FindByIdAsync(userId, cancellationToken);

        if (user is null)
        {
            return PasswordChangeOutcome.NoSuchAccount;
        }

        var result = await userManager.ChangePasswordAsync(user, currentPassword, newPassword);

        if (result.Succeeded)
        {
            return PasswordChangeOutcome.Changed;
        }

        bool wrongCurrentPassword = result.Errors.Any(error =>
            string.Equals(error.Code, "PasswordMismatch", StringComparison.Ordinal));

        return wrongCurrentPassword
            ? PasswordChangeOutcome.IncorrectCurrentPassword
            : PasswordChangeOutcome.Rejected(string.Join(" ", result.Errors.Select(error => error.Description)));
    }

    public async Task<UserProfile?> FindProfileAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var user = await directory.FindByIdAsync(userId, cancellationToken);

        if (user is null)
        {
            return null;
        }

        var roles = await userManager.GetRolesAsync(user);

        return new UserProfile(
            user.Id,
            user.Email ?? string.Empty,
            user.EmailConfirmed,
            [.. roles],
            user.CreatedAt,
            user.TwoFactorEnabled,
            user.PasswordHash is not null);
    }

    public async Task<AccountDeletionOutcome> DeleteAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var user = await directory.FindByIdAsync(userId, cancellationToken);

        if (user is null)
        {
            return AccountDeletionOutcome.NoSuchAccount;
        }

        var result = await userManager.DeleteAsync(user);

        return result.Succeeded ? AccountDeletionOutcome.Deleted : AccountDeletionOutcome.Rejected;
    }

    private static bool IdentityDerivedNoKey(CredentialCheckStatus outcome, AppUser user) =>
        outcome is CredentialCheckStatus.LockedOut or CredentialCheckStatus.EmailNotConfirmed
        || user.PasswordHash is null;

    private void SpendADecoyKeyDerivation(AppUser user, string password) =>
        userManager.PasswordHasher.VerifyHashedPassword(user, user.PasswordHash ?? DecoyPasswordHash, password);

    private static AccountCreationOutcome ToCreationOutcome(EnrolmentOutcome enrolled) => enrolled switch
    {
        { Status: EnrolmentStatus.Created, Account: { } account } => AccountCreationOutcome.Created(
            new AccountIdentity(account.Id, account.Email ?? string.Empty, account.TwoFactorEnabled),
            enrolled.ReplacedUserId),
        { Status: EnrolmentStatus.AddressTaken } => AccountCreationOutcome.AddressTaken,
        _ => AccountCreationOutcome.Rejected,
    };
}
