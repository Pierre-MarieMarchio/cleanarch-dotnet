using AppTemplate.Infrastructure.Auth.Features.Sessions.Configuration.Options;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace AppTemplate.Infrastructure.Auth.Features.Sessions.Adapters.Services;

public sealed class SessionTokenVerifier(IOptions<JwtOptions> jwtOptions)
{
    private readonly JsonWebTokenHandler _handler = new() { MapInboundClaims = true };

    public TokenValidationParameters CreateParameters()
    {
        var settings = jwtOptions.Value;

        return new TokenValidationParameters
        {
            ValidateIssuerSigningKey = true,

            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,

            ClockSkew = TimeSpan.FromSeconds(30),
            ValidIssuer = settings.Issuer,
            ValidAudience = settings.Audience,
            IssuerSigningKeys = settings.CreateValidationKeys(),

            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
        };
    }

    public Task<TokenValidationResult> ValidateAsync(string token) =>
        _handler.ValidateTokenAsync(token, CreateParameters());
}
