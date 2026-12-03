namespace AppTemplate.Architecture.Tests.Fixtures;

internal static class AnonymousActions
{
    internal static readonly string[] Names =
    [
        //#if (localAuth)
        "ConfirmEmail",
        "Login",
        "LoginWithExternalProvider",
        "LoginWithTwoFactor",
        "Logout",
        "BeginPasskeySignIn",
        "CompletePasskeySignIn",
        "Refresh",
        "Register",
        "RequestPasswordReset",
        "ResendConfirmationEmail",
        "ResetPassword",
        //#endif
    ];
}
