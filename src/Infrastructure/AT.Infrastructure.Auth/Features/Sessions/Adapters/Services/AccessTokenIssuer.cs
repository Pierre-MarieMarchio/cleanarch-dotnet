using System.Globalization;
using System.Security.Claims;
using AppTemplate.Application.Auth.Features.Sessions.Ports.AccessTokens;
using AppTemplate.Infrastructure.Auth.Common.Identity;
using AppTemplate.Infrastructure.Auth.Features.Sessions.Access.Tables;
using AppTemplate.Infrastructure.Auth.Features.Sessions.Configuration.Options;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace AppTemplate.Infrastructure.Auth.Features.Sessions.Adapters.Services;

internal sealed class AccessTokenIssuer(
    IAppUserDirectory directory,
    IRefreshTokenFamilyTable families,
    IOptions<JwtOptions> options,
    TimeProvider timeProvider) : IAccessTokenIssuer, IFirstAccessTokenIssuer
{
    private readonly JsonWebTokenHandler _handler = new();

    public async Task<IssuedAccessToken> IssueAsync(Guid userId, Guid sessionId, CancellationToken cancellationToken = default)
    {
        var user = await FindAccountAsync(userId, cancellationToken);

        var signedInAt = await families.FindCreatedAtAsync(userId, sessionId, cancellationToken)
            ?? throw new InvalidOperationException($"No session with id '{sessionId}' exists for account '{userId}'.");

        return await SignAsync(user, sessionId, signedInAt, cancellationToken);
    }

    public async Task<IssuedAccessToken> IssueFirstAsync(
        Guid userId,
        Guid sessionId,
        DateTimeOffset signedInAt,
        CancellationToken cancellationToken = default) =>
        await SignAsync(await FindAccountAsync(userId, cancellationToken), sessionId, signedInAt, cancellationToken);

    private async Task<AppUser> FindAccountAsync(Guid userId, CancellationToken cancellationToken) =>
        await directory.FindByIdAsync(userId, cancellationToken)
            ?? throw new InvalidOperationException($"No account with id '{userId}' exists.");

    private async Task<IssuedAccessToken> SignAsync(
        AppUser user,
        Guid sessionId,
        DateTimeOffset signedInAt,
        CancellationToken cancellationToken)
    {
        var claims = await directory.GenerateClaimsAsync(user, cancellationToken);

        var settings = options.Value;
        var issuedAt = timeProvider.GetUtcNow();
        var expiresAt = issuedAt.AddMinutes(settings.AccessTokenLifetimeInMinutes);

        var identity = new ClaimsIdentity(WithTheStampFingerprinted(claims, user.Id));
        identity.AddClaim(new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N")));

        identity.AddClaim(new Claim(JwtRegisteredClaimNames.Sid, sessionId.ToString()));
        identity.AddClaim(new Claim(
            JwtRegisteredClaimNames.AuthTime,
            signedInAt.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture),
            ClaimValueTypes.Integer64));

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = settings.Issuer,
            Audience = settings.Audience,
            Subject = identity,
            IssuedAt = issuedAt.UtcDateTime,
            NotBefore = issuedAt.UtcDateTime,
            Expires = expiresAt.UtcDateTime,
            SigningCredentials = new SigningCredentials(settings.CreateSigningKey(), SecurityAlgorithms.HmacSha256),
        };

        return new IssuedAccessToken(_handler.CreateToken(descriptor), expiresAt);
    }

    private static IEnumerable<Claim> WithTheStampFingerprinted(IReadOnlyCollection<Claim> claims, Guid userId)
    {
        var stamp = claims.FirstOrDefault(claim => claim.Type == SecurityStampVerifier.StampClaimType)
            ?? throw new InvalidOperationException($"Account '{userId}' has no security stamp to fingerprint.");

        return claims
            .Where(claim => claim != stamp)
            .Append(new Claim(SecurityStampVerifier.FingerprintClaimType, SecurityStampVerifier.FingerprintOf(stamp.Value)));
    }
}
