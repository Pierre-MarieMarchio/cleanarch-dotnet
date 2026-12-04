using System.Buffers.Text;
using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using AppTemplate.Application.Auth.Features.ExternalLogins.Ports.ExternalIdentity;
using AppTemplate.Infrastructure.Auth.Features.ExternalLogins.Access.Tables;
using AppTemplate.Infrastructure.Auth.Features.ExternalLogins.Adapters.Directories;
using AppTemplate.Infrastructure.Auth.Features.ExternalLogins.Adapters.Services;
using AppTemplate.Infrastructure.Auth.Features.ExternalLogins.Configuration.Options;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using NSubstitute;
using Shouldly;
using Xunit;

namespace AppTemplate.Infrastructure.Auth.UnitTests.Features.ExternalLogins.Adapters.Services;

public sealed class ExternalIdentityVerifierTests : IDisposable
{
    private const string _providerName = "google";
    private const string _issuer = "https://accounts.google.com";
    private const string _audience = "1234.apps.googleusercontent.com";
    private const string _subject = "108412345678901234567";
    private const string _currentKeyId = "current";
    private const string _rotatedKeyId = "rotated";
    private const string _ecKeyId = "ec";
    private const string _nonce = "a-value-the-client-drew-for-this-sign-in";
    private const string _entraVerificationClaim = "xms_edov";

    private readonly RSA _currentKey = RSA.Create(2048);
    private readonly RSA _rotatedKey = RSA.Create(2048);
    private readonly ECDsa _ecKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);

    private readonly ISigningKeyDirectory _signingKeys = Substitute.For<ISigningKeyDirectory>();
    private readonly SpentTokenLedger _spentTokens = new();
    private readonly FakeTimeProvider _clock = new(DateTimeOffset.UtcNow);

    private static readonly BigInteger _p256Order = BigInteger.Parse(
        "0FFFFFFFF00000000FFFFFFFFFFFFFFFFBCE6FAADA7179E84F3B9CAC2FC632551",
        NumberStyles.HexNumber,
        CultureInfo.InvariantCulture);

    private static CancellationToken TestToken => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _currentKey.Dispose();
        _rotatedKey.Dispose();
        _ecKey.Dispose();
    }

    [Fact]
    public async Task VerifyAsync_AcceptsATokenTheProviderSigned()
    {
        GivenTheProviderPublishes(PublicKey(_currentKey, _currentKeyId));

        var identity = await Verify(Token());

        identity.ShouldNotBeNull();
        identity.Provider.ShouldBe(_providerName);
        identity.Subject.ShouldBe(_subject);
        identity.Email.ShouldBe("someone@example.com");
        identity.EmailVerified.ShouldBeTrue();
    }

    [Fact]
    public async Task VerifyAsync_ReportsTheConfiguredProviderName_NotTheOneTheClientTyped()
    {
        GivenTheProviderPublishes(PublicKey(_currentKey, _currentKeyId));

        var identity = await Verify(Token(), presentedProvider: "GOOGLE");

        identity.ShouldNotBeNull();
        identity.Provider.ShouldBe(_providerName);
    }

    [Fact]
    public async Task VerifyAsync_RefusesAProviderNobodyConfigured()
    {
        GivenTheProviderPublishes(PublicKey(_currentKey, _currentKeyId));

        var identity = await Verify(Token(), presentedProvider: "okta");

        identity.ShouldBeNull();
        await _signingKeys.DidNotReceive().GetAsync(Arg.Any<ExternalIdentityProviderOptions>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task VerifyAsync_RefusesATokenSignedByAKeyTheProviderNeverPublished()
    {
        GivenTheProviderPublishes(PublicKey(_currentKey, _currentKeyId));

        var identity = await Verify(Token(credentials: Signing(_rotatedKey, _currentKeyId)));

        identity.ShouldBeRefusedAsInvalid();
    }

    [Fact]
    public async Task VerifyAsync_RefusesATokenMintedForAnotherAudience()
    {
        GivenTheProviderPublishes(PublicKey(_currentKey, _currentKeyId));

        var identity = await Verify(Token(audience: "9999.apps.googleusercontent.com"));

        identity.ShouldBeRefusedAsInvalid();
    }

    [Fact]
    public async Task VerifyAsync_RefusesATokenFromAnotherIssuer()
    {
        GivenTheProviderPublishes(PublicKey(_currentKey, _currentKeyId));

        var identity = await Verify(Token(issuer: "https://login.microsoftonline.com/tenant/v2.0"));

        identity.ShouldBeRefusedAsInvalid();
    }

    [Fact]
    public async Task VerifyAsync_RefusesATokenThatHasExpired()
    {
        GivenTheProviderPublishes(PublicKey(_currentKey, _currentKeyId));

        var identity = await Verify(Token(
            notBefore: DateTime.UtcNow.AddHours(-2),
            expires: DateTime.UtcNow.AddHours(-1)));

        identity.ShouldBeRefusedAsInvalid();
    }

    [Fact]
    public async Task VerifyAsync_RefusesATokenThatIsNotYetValid()
    {
        GivenTheProviderPublishes(PublicKey(_currentKey, _currentKeyId));

        var identity = await Verify(Token(
            notBefore: DateTime.UtcNow.AddHours(1),
            expires: DateTime.UtcNow.AddHours(2)));

        identity.ShouldBeRefusedAsInvalid();
    }

    [Fact]
    public async Task VerifyAsync_RefusesATokenSignedWithAnAlgorithmThisAdapterDoesNotAccept()
    {
        GivenTheProviderPublishes(PublicKey(_currentKey, _currentKeyId));

        var identity = await Verify(Token(credentials: Signing(algorithm: SecurityAlgorithms.RsaSha512)));

        identity.ShouldBeRefusedAsInvalid();
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-a-jwt")]
    [InlineData("a.b.c")]
    public async Task VerifyAsync_RefusesSomethingThatIsNotAToken(string idToken)
    {
        GivenTheProviderPublishes(PublicKey(_currentKey, _currentKeyId));

        (await Verify(idToken)).ShouldBeRefusedAsInvalid();
    }

    [Fact]
    public async Task VerifyAsync_RefusesAnAuthenticTokenThatNamesNoSubject()
    {
        GivenTheProviderPublishes(PublicKey(_currentKey, _currentKeyId));

        (await Verify(Token(new(Subject: null)))).ShouldBeRefusedAsInvalid();
    }

    [Fact]
    public async Task VerifyAsync_ReadsEmailVerifiedWhenTheProviderEncodesItAsAString()
    {
        GivenTheProviderPublishes(PublicKey(_currentKey, _currentKeyId));

        var identity = await Verify(Token(new(EmailVerified: "true")));

        identity.ShouldNotBeNull();
        identity.EmailVerified.ShouldBeTrue();
    }

    [Theory]
    [InlineData(false)]
    [InlineData("false")]
    [InlineData("yes")]
    [InlineData(1)]
    public async Task VerifyAsync_ReadsAnythingButTrueOrTheStringTrueAsUnverified(object emailVerified)
    {
        GivenTheProviderPublishes(PublicKey(_currentKey, _currentKeyId));

        var identity = await Verify(Token(new(EmailVerified: emailVerified)));

        identity.ShouldNotBeNull();
        identity.EmailVerified.ShouldBeFalse();
    }

    [Fact]
    public async Task VerifyAsync_ReadsTheVerificationClaimTheProviderIsConfiguredFor()
    {
        GivenTheProviderPublishes(PublicKey(_currentKey, _currentKeyId));

        var identity = await Verify(
            Token(new(WithEmailVerified: false, Extra: new() { [_entraVerificationClaim] = true })),
            emailVerifiedClaim: _entraVerificationClaim);

        identity.ShouldNotBeNull();
        identity.EmailVerified.ShouldBeTrue("Entra ID proves the address with xms_edov, never with email_verified.");
    }

    [Fact]
    public async Task VerifyAsync_IgnoresEmailVerifiedForAProviderConfiguredForAnotherClaim()
    {
        GivenTheProviderPublishes(PublicKey(_currentKey, _currentKeyId));

        var identity = await Verify(Token(), emailVerifiedClaim: _entraVerificationClaim);

        identity.ShouldNotBeNull();
        identity.EmailVerified.ShouldBeFalse("only the claim the provider is configured for proves the address.");
    }

    [Fact]
    public async Task VerifyAsync_TreatsAnAbsentEmailVerifiedAsFalse()
    {
        GivenTheProviderPublishes(PublicKey(_currentKey, _currentKeyId));

        var identity = await Verify(Token(new(WithEmailVerified: false)));

        identity.ShouldNotBeNull();
        identity.EmailVerified.ShouldBeFalse();
    }

    [Fact]
    public async Task VerifyAsync_AcceptsATokenCarryingNoAddress()
    {
        GivenTheProviderPublishes(PublicKey(_currentKey, _currentKeyId));

        var identity = await Verify(Token(new(Email: null)));

        identity.ShouldNotBeNull();
        identity.Email.ShouldBeNull();
    }

    [Fact]
    public async Task VerifyAsync_RefetchesTheKeySetWhenTheTokenNamesAKeyTheCacheDoesNotHold()
    {
        GivenTheProviderPublishes(PublicKey(_currentKey, _currentKeyId));
        _signingKeys.RefreshAsync(Arg.Any<ExternalIdentityProviderOptions>(), Arg.Any<CancellationToken>())
            .Returns([PublicKey(_rotatedKey, _rotatedKeyId)]);

        var identity = await Verify(Token(credentials: Signing(_rotatedKey, _rotatedKeyId)));

        identity.ShouldNotBeNull();
        await _signingKeys.Received(1)
            .RefreshAsync(Arg.Any<ExternalIdentityProviderOptions>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task VerifyAsync_DoesNotRefetchWhenTheNamedKeyIsHeldAndTheSignatureIsWrong()
    {
        GivenTheProviderPublishes(PublicKey(_currentKey, _currentKeyId));

        var identity = await Verify(Token(credentials: Signing(_rotatedKey, _currentKeyId)));

        identity.ShouldBeRefusedAsInvalid();
        await _signingKeys.DidNotReceive()
            .RefreshAsync(Arg.Any<ExternalIdentityProviderOptions>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task VerifyAsync_RefusesEveryTokenWhenNoKeyIsAvailable()
    {
        GivenTheProviderPublishes();

        (await Verify(Token())).ShouldBeRefusedAsInvalid();
    }

    [Fact]
    public async Task VerifyAsync_RefusesATokenBoundToAnotherNonce()
    {
        GivenTheProviderPublishes(PublicKey(_currentKey, _currentKeyId));

        (await Verify(Token(), nonce: "a-value-someone-else-drew")).ShouldBeRefusedAsInvalid();
        _spentTokens.Count.ShouldBe(0, "a refused token is never recorded, so the ledger holds only sign-ins.");
    }

    [Fact]
    public async Task VerifyAsync_RefusesATokenThatCarriesTheNonceItselfRatherThanItsHash()
    {
        GivenTheProviderPublishes(PublicKey(_currentKey, _currentKeyId));

        (await Verify(Token(new(Nonce: _nonce)))).ShouldBeRefusedAsInvalid();
    }

    [Fact]
    public async Task VerifyAsync_RefusesATokenBoundToNoNonce()
    {
        GivenTheProviderPublishes(PublicKey(_currentKey, _currentKeyId));

        (await Verify(Token(new(Nonce: null)))).ShouldBeRefusedAsInvalid();
    }

    [Fact]
    public async Task VerifyAsync_RefusesASignInWithoutANonce_WhileTheProviderRequiresOne()
    {
        GivenTheProviderPublishes(PublicKey(_currentKey, _currentKeyId));

        (await Verify(Token(new(Nonce: null)), nonce: null)).ShouldBeRefusedAsInvalid();
    }

    [Fact]
    public async Task VerifyAsync_AcceptsASignInWithoutANonce_WhenTheProviderDoesNotRequireOne()
    {
        GivenTheProviderPublishes(PublicKey(_currentKey, _currentKeyId));

        (await Verify(Token(new(Nonce: null)), nonce: null, requireNonce: false)).ShouldNotBeNull();
    }

    [Fact]
    public async Task VerifyAsync_StillChecksANonceTheClientSends_WhenTheProviderDoesNotRequireOne()
    {
        GivenTheProviderPublishes(PublicKey(_currentKey, _currentKeyId));

        (await Verify(Token(), nonce: "a-value-someone-else-drew", requireNonce: false)).ShouldBeRefusedAsInvalid();
    }

    [Fact]
    public async Task VerifyAsync_AcceptsATokenOnce_EvenWhenTheProviderDoesNotRequireANonce()
    {
        GivenTheProviderPublishes(PublicKey(_currentKey, _currentKeyId));
        string idToken = Token(new(Nonce: null));

        (await Verify(idToken, nonce: null, requireNonce: false)).ShouldNotBeNull();
        (await Verify(idToken, nonce: null, requireNonce: false)).ShouldBeRefusedAsInvalid();
    }

    [Fact]
    public async Task VerifyAsync_AcceptsATokenOnce()
    {
        GivenTheProviderPublishes(PublicKey(_currentKey, _currentKeyId));
        string idToken = Token();

        (await Verify(idToken)).ShouldNotBeNull();
        (await Verify(idToken)).ShouldBeRefusedAsInvalid();
    }

    [Fact]
    public async Task VerifyAsync_AcceptsAnEcdsaSignatureRewrittenWithItsOtherS()
    {
        GivenTheProviderPublishes(PublicKey(_ecKey, _ecKeyId));
        string idToken = EcToken();

        string rewritten = WithTheOtherEcdsaS(idToken);

        rewritten.ShouldNotBe(idToken);
        (await Verify(rewritten)).ShouldNotBeNull(
            "(r, n - s) verifies wherever (r, s) does, so anyone holding a token can write a second one that "
            + "differs only in its signature: the string a client sends cannot key the single use.");
    }

    [Fact]
    public async Task VerifyAsync_RefusesATokenSpentUnderItsOtherEcdsaSignature()
    {
        GivenTheProviderPublishes(PublicKey(_ecKey, _ecKeyId));
        string idToken = EcToken();

        (await Verify(idToken)).ShouldNotBeNull();
        (await Verify(WithTheOtherEcdsaS(idToken))).ShouldBeRefusedAsInvalid();
    }

    [Fact]
    public async Task VerifyAsync_AcceptsATokenUntilOneClockSkewPastItsExpiry_OnItsOwnClock()
    {
        GivenTheProviderPublishes(PublicKey(_currentKey, _currentKeyId));
        var expires = DateTimeOffset.FromUnixTimeSeconds(_clock.GetUtcNow().AddMinutes(5).ToUnixTimeSeconds());

        _clock.SetUtcNow(expires.AddSeconds(30));
        (await Verify(Token(new(Subject: "on-time"), expires: expires.UtcDateTime))).ShouldNotBeNull();

        _clock.SetUtcNow(expires.AddSeconds(31));
        (await Verify(Token(new(Subject: "late"), expires: expires.UtcDateTime))).ShouldBeRefusedAsInvalid();
    }

    [Fact]
    public async Task VerifyAsync_AcceptsATokenFromOneClockSkewBeforeItsStart_OnItsOwnClock()
    {
        GivenTheProviderPublishes(PublicKey(_currentKey, _currentKeyId));
        var notBefore = DateTimeOffset.FromUnixTimeSeconds(_clock.GetUtcNow().AddMinutes(5).ToUnixTimeSeconds());
        var expires = notBefore.AddMinutes(5).UtcDateTime;

        _clock.SetUtcNow(notBefore.AddSeconds(-31));
        (await Verify(Token(new(Subject: "early"), notBefore: notBefore.UtcDateTime, expires: expires))).ShouldBeRefusedAsInvalid();

        _clock.SetUtcNow(notBefore.AddSeconds(-30));
        (await Verify(Token(new(Subject: "on-time"), notBefore: notBefore.UtcDateTime, expires: expires))).ShouldNotBeNull();
    }

    [Fact]
    public async Task VerifyAsync_KeepsATokenSpentWhileAnInstanceCouldAcceptIt_AndForgetsItTwoClockSkewsAfterItExpires()
    {
        GivenTheProviderPublishes(PublicKey(_currentKey, _currentKeyId));
        var expires = DateTimeOffset.FromUnixTimeSeconds(_clock.GetUtcNow().AddMinutes(5).ToUnixTimeSeconds());
        var later = expires.AddMinutes(10).UtcDateTime;
        string first = Token(expires: expires.UtcDateTime);

        (await Verify(first)).ShouldNotBeNull();
        _spentTokens.ExpiryOfTheOnlyEntry.ShouldBe(expires);

        _clock.SetUtcNow(expires.AddSeconds(30));
        (await Verify(first)).ShouldBeRefusedAsInvalid(
            "one clock skew past its expiry the token still passes the lifetime check, so only its entry refuses it.");

        _clock.SetUtcNow(expires.AddSeconds(59));
        (await Verify(Token(new(Subject: "second"), expires: later))).ShouldNotBeNull();
        _spentTokens.Count.ShouldBe(2, "an instance whose clock runs one skew behind could still accept the first token.");

        _clock.SetUtcNow(expires.AddSeconds(60));
        (await Verify(Token(new(Subject: "third"), expires: later))).ShouldNotBeNull();
        _spentTokens.Count.ShouldBe(2, "two clock skews past its expiry no instance accepts the first token, so its entry goes.");
    }

    [Fact]
    public async Task VerifyAsync_ObservesCancellationOnEntry()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(
            () => CreateVerifier().VerifyAsync(_providerName, Token(), _nonce, cancelled.Token));
    }

    private void GivenTheProviderPublishes(params SecurityKey[] keys) =>
        _signingKeys.GetAsync(Arg.Any<ExternalIdentityProviderOptions>(), Arg.Any<CancellationToken>())
            .Returns(keys);

    private Task<VerifiedExternalIdentity?> Verify(
        string idToken,
        string presentedProvider = _providerName,
        string? nonce = _nonce,
        string emailVerifiedClaim = "email_verified",
        bool requireNonce = true) =>
        CreateVerifier(emailVerifiedClaim, requireNonce).VerifyAsync(presentedProvider, idToken, nonce, TestToken);

    private ExternalIdentityVerifier CreateVerifier(string emailVerifiedClaim = "email_verified", bool requireNonce = true)
    {
        var provider = new ExternalIdentityProviderOptions
        {
            Name = _providerName,
            JwksUri = "https://www.googleapis.com/oauth2/v3/certs",
            EmailVerifiedClaim = emailVerifiedClaim,
            RequireNonce = requireNonce,
        };

        provider.Issuers.Add(_issuer);
        provider.Audiences.Add(_audience);

        var options = new ExternalIdentityOptions();
        options.Providers.Add(provider);

        return new ExternalIdentityVerifier(
            new OptionsWrapper<ExternalIdentityOptions>(options),
            _signingKeys,
            _spentTokens,
            _clock);
    }

    private static RsaSecurityKey PublicKey(RSA key, string keyId) =>
        new(key.ExportParameters(includePrivateParameters: false)) { KeyId = keyId };

    private static ECDsaSecurityKey PublicKey(ECDsa key, string keyId) =>
        new(ECDsa.Create(key.ExportParameters(includePrivateParameters: false))) { KeyId = keyId };

    private sealed record TokenClaims(
        string? Subject = _subject,
        string? Email = "someone@example.com",
        object? EmailVerified = null,
        bool WithEmailVerified = true,
        string? Nonce = "",
        Dictionary<string, object>? Extra = null);

    private SigningCredentials Signing(
        RSA? key = null,
        string keyId = _currentKeyId,
        string algorithm = SecurityAlgorithms.RsaSha256) =>
        new(new RsaSecurityKey(key ?? _currentKey) { KeyId = keyId }, algorithm);

    private string Token(
        TokenClaims? presented = null,
        string issuer = _issuer,
        string audience = _audience,
        DateTime? notBefore = null,
        DateTime? expires = null,
        SigningCredentials? credentials = null)
    {
        var (subject, email, emailVerified, withEmailVerified, nonceClaim, extraClaims) = presented ?? new TokenClaims();
        var claims = new Dictionary<string, object>(extraClaims ?? [], StringComparer.Ordinal);

        if (nonceClaim is not null)
        {
            claims[JwtRegisteredClaimNames.Nonce] = nonceClaim.Length == 0 ? NonceHash(_nonce) : nonceClaim;
        }

        if (subject is not null)
        {
            claims[JwtRegisteredClaimNames.Sub] = subject;
        }

        if (email is not null)
        {
            claims[JwtRegisteredClaimNames.Email] = email;
        }

        if (withEmailVerified)
        {
            claims[JwtRegisteredClaimNames.EmailVerified] = emailVerified ?? true;
        }

        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = issuer,
            Audience = audience,
            NotBefore = notBefore ?? DateTime.UtcNow.AddMinutes(-1),
            Expires = expires ?? DateTime.UtcNow.AddMinutes(5),
            Claims = claims,
            SigningCredentials = credentials ?? Signing(),
        });
    }

    private string EcToken() =>
        Token(credentials: new SigningCredentials(
            new ECDsaSecurityKey(_ecKey) { KeyId = _ecKeyId },
            SecurityAlgorithms.EcdsaSha256));

    private static string WithTheOtherEcdsaS(string idToken)
    {
        int signatureStart = idToken.LastIndexOf('.') + 1;
        byte[] signature = Base64Url.DecodeFromChars(idToken.AsSpan(signatureStart));
        var s = new BigInteger(signature.AsSpan(32), isUnsigned: true, isBigEndian: true);
        byte[] otherS = (_p256Order - s).ToByteArray(isUnsigned: true, isBigEndian: true);

        signature.AsSpan(32).Clear();
        otherS.CopyTo(signature.AsSpan(signature.Length - otherS.Length));

        return string.Concat(idToken.AsSpan(0, signatureStart), Base64Url.EncodeToString(signature));
    }

    private static string NonceHash(string nonce) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(nonce)));
}

internal sealed class SpentTokenLedger : ISpentExternalTokenTable
{
    private readonly Dictionary<string, DateTimeOffset> _spent = new(StringComparer.Ordinal);

    public int Count => _spent.Count;

    public DateTimeOffset ExpiryOfTheOnlyEntry => _spent.Values.Single();

    public Task<bool> TrySpendAsync(
        string tokenHash,
        DateTimeOffset expiresAt,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(_spent.TryAdd(tokenHash, expiresAt));

    public Task<int> PurgeExpiredAsync(DateTimeOffset cutoff, CancellationToken cancellationToken = default)
    {
        var expired = _spent.Where(entry => entry.Value <= cutoff).Select(entry => entry.Key).ToList();

        expired.ForEach(tokenHash => _spent.Remove(tokenHash));

        return Task.FromResult(expired.Count);
    }
}

internal static class ExternalIdentityRefusalAssertions
{
    internal static void ShouldBeRefusedAsInvalid(this VerifiedExternalIdentity? identity, string? reason = null) =>
        identity.ShouldBeNull(reason);
}
