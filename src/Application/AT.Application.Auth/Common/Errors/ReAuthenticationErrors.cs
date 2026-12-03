using AppTemplate.Application.Auth.Common.Policies;
using AppTemplate.Application.Core.Common.Results;
using AppTemplate.Application.Core.Common.Validation;

namespace AppTemplate.Application.Auth.Common.Errors;

public static class ReAuthenticationErrors
{
    public static Error ReAuthenticationRequired { get; } = Error.InsufficientUserAuthentication(
        "auth.account.reAuthenticationRequired",
        "Sign in again and retry within five minutes.",
        ReAuthenticationPolicy.RecentSignInWindow);

    public static Error MissingCurrentPassword { get; } = ValidationError.ForField(
        "currentPassword",
        "The current password is required.");

    public static Error IncorrectCurrentPassword { get; } = ValidationError.ForField(
        "currentPassword",
        "The current password is incorrect.");

    public static Error MissingTwoFactorCode { get; } = ValidationError.ForField(
        "twoFactorCode",
        "A two-factor code is required.");

    public static Error InvalidTwoFactorConfirmationCode { get; } = ValidationError.ForField(
        "twoFactorCode",
        "The verification code is incorrect or has expired.");

    public static Error AccountLockedOut { get; } = Error.Forbidden(
        "auth.account.lockedOut",
        "The account is locked out after too many failed attempts. Retry once the lockout ends.");
}
