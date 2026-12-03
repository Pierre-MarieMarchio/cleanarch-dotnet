using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using AppTemplate.Application.Auth.Features.ExternalLogins.Ports.ExternalIdentity;
using AppTemplate.Infrastructure.Auth.Features.ExternalLogins.Access.Tables;
using AppTemplate.Infrastructure.Auth.Features.ExternalLogins.Adapters.Directories;
using AppTemplate.Infrastructure.Auth.Features.ExternalLogins.Configuration.Options;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace AppTemplate.Infrastructure.Auth.Features.ExternalLogins.Adapters.Services;

internal sealed class ExternalIdentityVerifier(
    IOptions<ExternalIdentityOptions> options,
    ISigningKeyDirectory signingKeys,
    ISpentExternalTokenTable spentTokens,
    TimeProvider timeProvider) : IExternalIdentityVerifier
{
    private static readonly JsonWebTokenHandler _handler = new();

    private static readonly string[] _permittedAlgorithms =
    [
        SecurityAlgorithms.RsaSha256,
        SecurityAlgorithms.EcdsaSha256,
    ];

    private static readonly TimeSpan _clockSkew = TimeSpan.FromSeconds(30);

    public async Task<VerifiedExternalIdentity?> VerifyAsync(
        string provider,
        string idToken,
        string? nonce,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var configured = options.Value.Find(provider);

        if (configured is null)
        {
            return null;
        }

        var keys = await signingKeys.GetAsync(configured, cancellationToken);
        var validation = await ValidateAsync(idToken, configured, keys);

        if (validation is { IsValid: false, Exception: SecurityTokenSignatureKeyNotFoundException })
        {
            keys = await signingKeys.RefreshAsync(configured, cancellationToken);
            validation = await ValidateAsync(idToken, configured, keys);
        }

        if (!validation.IsValid
            || validation.SecurityToken is not JsonWebToken token
            || !IsBoundTo(token, nonce, configured.RequireNonce)
            || !token.TryGetPayloadValue(JwtRegisteredClaimNames.Sub, out string? subject)
            || string.IsNullOrWhiteSpace(subject)
            || !await TrySpendAsync(token, cancellationToken))
        {
            return null;
        }

        return new VerifiedExternalIdentity(
            configured.Name,
            subject,
            ReadEmail(token),
            ReadEmailVerified(token, configured.EmailVerifiedClaim));
    }

    private Task<TokenValidationResult> ValidateAsync(
        string idToken,
        ExternalIdentityProviderOptions provider,
        IReadOnlyCollection<SecurityKey> keys) =>
        _handler.ValidateTokenAsync(
            idToken,
            new TokenValidationParameters
            {
                RequireSignedTokens = true,
                RequireExpirationTime = true,
                ValidateIssuerSigningKey = true,
                ValidateIssuer = true,
                ValidateAudience = true,
                ValidateLifetime = true,

                ValidIssuers = provider.Issuers,
                ValidAudiences = provider.Audiences,
                IssuerSigningKeys = keys,
                ValidAlgorithms = _permittedAlgorithms,
                ClockSkew = _clockSkew,
                LifetimeValidator = IsWithinLifetime,
            });

    private bool IsWithinLifetime(
        DateTime? notBefore,
        DateTime? expires,
        SecurityToken token,
        TokenValidationParameters parameters)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;

        return expires is { } until
            && now <= until.Add(_clockSkew)
            && (notBefore is not { } from || now >= from.Subtract(_clockSkew));
    }

    private static bool IsBoundTo(JsonWebToken token, string? nonce, bool required) =>
        nonce is null
            ? !required
            : token.TryGetPayloadValue(JwtRegisteredClaimNames.Nonce, out string? bound)
                && string.Equals(bound, NonceHash(nonce), StringComparison.Ordinal);

    private static string NonceHash(string nonce) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(nonce)));

    private async Task<bool> TrySpendAsync(JsonWebToken token, CancellationToken cancellationToken)
    {
        await spentTokens.PurgeExpiredAsync(timeProvider.GetUtcNow().Subtract(2 * _clockSkew), cancellationToken);

        return await spentTokens.TrySpendAsync(
            Base64Url.EncodeToString(SHA256.HashData(Encoding.UTF8.GetBytes($"{token.EncodedHeader}.{token.EncodedPayload}"))),
            new DateTimeOffset(token.ValidTo, TimeSpan.Zero),
            cancellationToken);
    }

    private static string? ReadEmail(JsonWebToken token) =>
        token.TryGetPayloadValue(JwtRegisteredClaimNames.Email, out string? email)
            && !string.IsNullOrWhiteSpace(email)
                ? email
                : null;

    private static bool ReadEmailVerified(JsonWebToken token, string claim) =>
        token.TryGetPayloadValue(claim, out object? proof)
            && proof switch
            {
                bool verified => verified,
                string text => string.Equals(text, "true", StringComparison.Ordinal),
                _ => false,
            };
}
