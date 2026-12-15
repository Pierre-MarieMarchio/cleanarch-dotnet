using AppTemplate.Infrastructure.Auth.Common.Identity;
using Microsoft.AspNetCore.Identity;

namespace AppTemplate.Infrastructure.Auth.Features.Accounts.Adapters.Services;

internal static class SubmittedValuesVerifier
{
    internal static async Task<List<IdentityError>> RefusalsAsync(
        UserManager<AppUser> userManager,
        AppUser candidate,
        string password)
    {
        var refusals = new List<IdentityError>();

        foreach (var validator in userManager.PasswordValidators)
        {
            refusals.AddRange((await validator.ValidateAsync(userManager, candidate, password)).Errors);
        }

        foreach (var validator in userManager.UserValidators)
        {
            refusals.AddRange((await validator.ValidateAsync(userManager, candidate)).Errors.Where(error => !IsDuplicate(error)));
        }

        return refusals;
    }

    internal static (string? EmailRejection, string? PasswordRejection) Describe(IReadOnlyCollection<IdentityError> refusals)
    {
        var byField = refusals.ToLookup(
            error => error.Code is nameof(IdentityErrorDescriber.InvalidUserName)
                or nameof(IdentityErrorDescriber.InvalidEmail),
            error => error.Description);

        return (JoinOrNull(byField[true]), JoinOrNull(byField[false]));
    }

    internal static bool IsDuplicate(IdentityError error) =>
        error.Code is nameof(IdentityErrorDescriber.DuplicateUserName) or nameof(IdentityErrorDescriber.DuplicateEmail);

    private static string? JoinOrNull(IEnumerable<string> descriptions) =>
        descriptions.Any() ? string.Join(" ", descriptions) : null;
}
