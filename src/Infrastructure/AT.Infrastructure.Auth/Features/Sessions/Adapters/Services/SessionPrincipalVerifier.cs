using System.Security.Claims;
using AppTemplate.Infrastructure.Auth.Features.Sessions.Access.Tables;
using Microsoft.IdentityModel.JsonWebTokens;

namespace AppTemplate.Infrastructure.Auth.Features.Sessions.Adapters.Services;

public sealed class SessionPrincipalVerifier
{
    private readonly SecurityStampVerifier _stamps;
    private readonly IRefreshTokenFamilyTable _families;

    internal SessionPrincipalVerifier(SecurityStampVerifier stamps, IRefreshTokenFamilyTable families)
    {
        _stamps = stamps;
        _families = families;
    }

    public async Task<string?> RejectionOfAsync(ClaimsPrincipal? principal, CancellationToken cancellationToken = default)
    {
        if (principal?.Identity is not ClaimsIdentity identity || !identity.Claims.Any())
        {
            return "This token carries no claims.";
        }

        if (identity.FindFirst(SecurityStampVerifier.FingerprintClaimType) is null)
        {
            return "This token carries no security stamp fingerprint.";
        }

        if (!Guid.TryParse(identity.FindFirst(JwtRegisteredClaimNames.Sid)?.Value, out var sessionId))
        {
            return "This token carries no session.";
        }

        if (!Guid.TryParse(identity.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var userId))
        {
            return "This token names no account.";
        }

        if (!await _families.IsLiveAsync(userId, sessionId, cancellationToken))
        {
            return "This token's session has ended.";
        }

        return await _stamps.IsCurrentAsync(principal) ? null : "This token's security stamp is no longer valid.";
    }
}
