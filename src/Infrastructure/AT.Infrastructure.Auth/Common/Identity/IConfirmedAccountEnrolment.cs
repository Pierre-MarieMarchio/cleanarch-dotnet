namespace AppTemplate.Infrastructure.Auth.Common.Identity;

internal interface IConfirmedAccountEnrolment
{
    Task<EnrolmentOutcome> EnrolAsync(
        Func<AppUser> newAccount,
        Func<AppUser, Task<bool>> completeAsync,
        CancellationToken cancellationToken = default);
}
