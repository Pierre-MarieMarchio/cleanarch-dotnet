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
        "ResendRegistrationCode",
        "ResetPassword",
        "VerifyRegistration",
        //#endif
    ];

    internal static readonly string[] FluentEndpoints =
    [
        "AT.Api/Common/Hosting/HealthEndpoints.cs: MapHealthChecks(PathPrefix)",
        "AT.Api/Common/Hosting/HealthEndpoints.cs: MapHealthChecks(_readyPath)",
        "AT.Api/Program.cs: MapOpenApi()",
        "AT.Api/Program.cs: MapScalarApiReference(...)",
        /*#if (presentationBlazorServer)
        "AT.PresentationAppPortal/Common/Hosting/HealthEndpoints.cs: MapHealthChecks(\"/health\")",
        "AT.PresentationAppPortal/Common/Hosting/HealthEndpoints.cs: MapHealthChecks(\"/health/ready\")",
        "AT.PresentationAppPortal/Program.cs: MapStaticAssets()",
        #endif*/
        /*#if (presentationBlazorServer && externalAuth)
        "AT.PresentationAppPortal/Features/ExternalIdentity/Composition/ExternalSignInComposition.cs: MapGet(SignInPath)",
        #endif*/
        /*#if (presentationMcp)
        "AT.PresentationAppMcp/Common/Hosting/HealthEndpoints.cs: MapHealthChecks(\"/health\")",
        "AT.PresentationAppMcp/Common/Hosting/HealthEndpoints.cs: MapHealthChecks(\"/health/ready\")",
        #endif*/
    ];
}
