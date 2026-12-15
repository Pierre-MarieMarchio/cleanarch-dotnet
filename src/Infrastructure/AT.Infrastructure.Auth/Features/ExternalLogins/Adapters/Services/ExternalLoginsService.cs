using AppTemplate.Application.Auth.Features.Accounts.Ports.Accounts;
using AppTemplate.Application.Auth.Features.Accounts.Ports.PendingRegistrations;
using AppTemplate.Application.Auth.Features.ExternalLogins.Ports.ExternalLogins;
using AppTemplate.Application.Core.Common.Localization;
using AppTemplate.Infrastructure.Auth.Common.Identity;
using Microsoft.AspNetCore.Identity;

namespace AppTemplate.Infrastructure.Auth.Features.ExternalLogins.Adapters.Services;

internal sealed class ExternalLoginsService(
    UserManager<AppUser> userManager,
    IAppUserDirectory directory,
    IConfirmedAccountEnrolment enrolment,
    IPendingRegistrations pendingRegistrations,
    ICurrentLanguage currentLanguage,
    TimeProvider timeProvider) : IExternalLoginsService
{
    public async Task<AccountIdentity?> FindByExternalLoginAsync(
        string provider,
        string subject,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var user = await userManager.FindByLoginAsync(provider, subject);

        return user is null ? null : ToAccountIdentity(user);
    }

    public async Task<LocalAccountMatch?> FindByEmailAsync(
        string email,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var user = await userManager.FindByEmailAsync(email);

        return user is null ? null : new LocalAccountMatch(ToAccountIdentity(user), user.EmailConfirmed);
    }

    public async Task<bool> LinkAsync(
        Guid userId,
        string provider,
        string subject,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var user = await directory.FindByIdAsync(userId, cancellationToken);

        if (user is null)
        {
            return false;
        }

        var result = await userManager.AddLoginAsync(user, new UserLoginInfo(provider, subject, provider));

        return result.Succeeded;
    }

    public async Task<AccountCreationOutcome> ProvisionAsync(
        string email,
        string provider,
        string subject,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var enrolled = await enrolment.EnrolAsync(
            () => new AppUser
            {
                UserName = email,
                Email = email,
                EmailConfirmed = true,
                CreatedAt = timeProvider.GetUtcNow(),
                Language = currentLanguage.Tag,
            },
            async user =>
            {
                if (!(await userManager.AddLoginAsync(user, new UserLoginInfo(provider, subject, provider))).Succeeded)
                {
                    return false;
                }

                await pendingRegistrations.DeleteForAddressAsync(email, cancellationToken);

                return true;
            },
            cancellationToken);

        return ToCreationOutcome(enrolled);
    }

    private static AccountIdentity ToAccountIdentity(AppUser user) =>
        new(user.Id, user.Email ?? string.Empty, user.TwoFactorEnabled);

    private static AccountCreationOutcome ToCreationOutcome(EnrolmentOutcome enrolled) => enrolled switch
    {
        { Status: EnrolmentStatus.Created, Account: { } account } => AccountCreationOutcome.Created(
            new AccountIdentity(account.Id, account.Email ?? string.Empty, account.TwoFactorEnabled),
            enrolled.ReplacedUserId),
        { Status: EnrolmentStatus.AddressTaken } => AccountCreationOutcome.AddressTaken,
        _ => AccountCreationOutcome.Rejected,
    };
}
