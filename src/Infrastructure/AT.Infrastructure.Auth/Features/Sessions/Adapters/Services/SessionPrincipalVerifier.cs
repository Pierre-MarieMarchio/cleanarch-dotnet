using System.Security.Claims;
using Microsoft.IdentityModel.JsonWebTokens;

namespace AppTemplate.Infrastructure.Auth.Features.Sessions.Adapters.Services;

public sealed class SessionPrincipalVerifier
{
    private readonly SecurityStampVerifier _stamps;

    internal SessionPrincipalVerifier(SecurityStampVerifier stamps) => _stamps = stamps;

    public async Task<string?> RejectionOfAsync(ClaimsPrincipal? principal)
    {
        if (principal?.Identity is not ClaimsIdentity identity || !identity.Claims.Any())
        {
            return "This token carries no claims.";
        }

        if (identity.FindFirst(SecurityStampVerifier.FingerprintClaimType) is null)
        {
            return "This token carries no security stamp fingerprint.";
        }

        if (!Guid.TryParse(identity.FindFirst(JwtRegisteredClaimNames.Sid)?.Value, out _))
        {
            return "This token carries no session.";
        }

        return await _stamps.IsCurrentAsync(principal) ? null : "This token's security stamp is no longer valid.";
    }
}
