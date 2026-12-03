using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;

namespace AppTemplate.PresentationAppMcp.Common.Security;

internal static class ToolPolicies
{
    internal const string Read = "ReadTools";

    internal const string Write = "WriteTools";

    internal const string ScopeClaim = "scope";

    internal const string EntraScopeClaim = "scp";

    internal static AuthorizationPolicyBuilder RequireScope(this AuthorizationPolicyBuilder policy, string scope)
    {
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentException.ThrowIfNullOrEmpty(scope);

        return policy.RequireAssertion(context => Grants(context.User, scope));
    }

    private static bool Grants(ClaimsPrincipal caller, string scope)
    {
        string entraScope = WithoutApplicationIdUri(scope);

        return caller.Claims.Any(claim => claim.Type switch
        {
            ScopeClaim => Scopes(claim).Contains(scope, StringComparer.Ordinal),
            EntraScopeClaim => Scopes(claim).Any(granted => granted == scope || granted == entraScope),
            _ => false,
        });
    }

    private static string[] Scopes(Claim claim) => claim.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries);

    private static string WithoutApplicationIdUri(string scope) =>
        Uri.TryCreate(scope, UriKind.Absolute, out _) ? scope[(scope.LastIndexOf('/') + 1)..] : scope;
}
