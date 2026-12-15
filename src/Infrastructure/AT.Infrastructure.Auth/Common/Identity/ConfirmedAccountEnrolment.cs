using AppTemplate.Infrastructure.Auth.Common.Contexts;
using AppTemplate.Infrastructure.Core.Common.Contexts;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace AppTemplate.Infrastructure.Auth.Common.Identity;

internal sealed class ConfirmedAccountEnrolment(
    AuthDbContext context,
    UserManager<AppUser> userManager) : IConfirmedAccountEnrolment
{
    public async Task<EnrolmentOutcome> EnrolAsync(
        Func<AppUser> newAccount,
        Func<AppUser, Task<bool>> completeAsync,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(newAccount);
        ArgumentNullException.ThrowIfNull(completeAsync);
        cancellationToken.ThrowIfCancellationRequested();

        var attempt = new Attempt(newAccount, completeAsync);

        try
        {
            return await context.Database.CreateExecutionStrategy().ExecuteAsync(
                attempt,
                EnrolInATransactionAsync,
                VerifyCommittedAsync,
                cancellationToken);
        }
        catch (DbUpdateException exception) when (DatabaseProvider.IsUniqueViolation(exception))
        {
            return EnrolmentOutcome.AddressTaken;
        }
        finally
        {
            context.ChangeTracker.Clear();
        }
    }

    private async Task<EnrolmentOutcome> EnrolInATransactionAsync(
        Attempt attempt,
        CancellationToken cancellationToken)
    {
        context.ChangeTracker.Clear();
        attempt.Committing = null;

        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);

        var outcome = await EnrolAsync(attempt);

        if (outcome.Status is EnrolmentStatus.Created)
        {
            attempt.Committing = outcome;
            await transaction.CommitAsync(cancellationToken);
        }
        else
        {
            await transaction.RollbackAsync(cancellationToken);
        }

        return outcome;
    }

    private async Task<EnrolmentOutcome> EnrolAsync(Attempt attempt)
    {
        var account = attempt.NewAccount();
        string email = account.Email ?? throw new InvalidOperationException("A new account needs an address.");
        var holder = await userManager.FindByEmailAsync(email);

        if (holder is { EmailConfirmed: true })
        {
            return EnrolmentOutcome.AddressTaken;
        }

        if (holder is not null && !(await userManager.DeleteAsync(holder)).Succeeded)
        {
            return EnrolmentOutcome.Rejected;
        }

        var created = await userManager.CreateAsync(account);

        if (!created.Succeeded)
        {
            return created.Errors.Any(IsDuplicate) ? EnrolmentOutcome.AddressTaken : EnrolmentOutcome.Rejected;
        }

        return await attempt.CompleteAsync(account)
            ? EnrolmentOutcome.Created(account, holder?.Id)
            : EnrolmentOutcome.Rejected;
    }

    private async Task<ExecutionResult<EnrolmentOutcome>> VerifyCommittedAsync(
        Attempt attempt,
        CancellationToken cancellationToken)
    {
        bool committed = attempt.Committing is { Account: { } account }
            && await context.Users.AsNoTracking().AnyAsync(user => user.Id == account.Id, cancellationToken);

        return new ExecutionResult<EnrolmentOutcome>(committed, attempt.Committing ?? EnrolmentOutcome.Rejected);
    }

    private static bool IsDuplicate(IdentityError error) =>
        error.Code is nameof(IdentityErrorDescriber.DuplicateUserName) or nameof(IdentityErrorDescriber.DuplicateEmail);

    private sealed class Attempt(Func<AppUser> newAccount, Func<AppUser, Task<bool>> completeAsync)
    {
        public Func<AppUser> NewAccount { get; } = newAccount;

        public Func<AppUser, Task<bool>> CompleteAsync { get; } = completeAsync;

        public EnrolmentOutcome? Committing { get; set; }
    }
}
