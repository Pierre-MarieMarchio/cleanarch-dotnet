using System.Security.Claims;
using AppTemplate.Infrastructure.Auth.Features.Accounts.Adapters.Directories;
using AppTemplate.Infrastructure.Auth.Features.Accounts.Rows.Models;
using AppTemplate.Infrastructure.Auth.Features.Sessions.Access.Tables;
using AppTemplate.Infrastructure.Auth.Features.Sessions.Adapters.Services;
using AppTemplate.Infrastructure.Auth.Features.Sessions.Configuration.Options;
using AppTemplate.Infrastructure.Auth.UnitTests.Fixtures;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Microsoft.IdentityModel.JsonWebTokens;
using NSubstitute;
using Shouldly;
using Xunit;

namespace AppTemplate.Infrastructure.Auth.UnitTests.Features.Sessions.Adapters.Services;

public sealed class AccessTokenIssuerTests
{
    private static readonly Guid _userId = Guid.CreateVersion7();

    private static readonly string _stamp = Guid.CreateVersion7().ToString("N");

    private readonly IAppUserDirectory _directory = Substitute.For<IAppUserDirectory>();
    private readonly IRefreshTokenFamilyTable _families = Substitute.For<IRefreshTokenFamilyTable>();
    private readonly FakeTimeProvider _clock = TheClock.Start();

    public AccessTokenIssuerTests() =>
        _families.FindCreatedAtAsync(_userId, Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(_clock.GetUtcNow());

    private static CancellationToken TestToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AnIssuedToken_CarriesTheSessionItWasIssuedIn_AsTheShortSidClaim()
    {
        var sessionId = Guid.CreateVersion7();
        GivenTheAccountHolds(ClaimTypes.NameIdentifier, _userId.ToString());

        var issued = await CreateIssuer().IssueAsync(_userId, sessionId, TestToken);

        var token = new JsonWebToken(issued.Value);
        token.GetClaim(JwtRegisteredClaimNames.Sid).Value.ShouldBe(sessionId.ToString());
    }

    [Fact]
    public async Task TheSidClaim_ParsesBackAsTheSessionItWasIssuedIn()
    {
        var sessionId = Guid.CreateVersion7();
        GivenTheAccountHolds(ClaimTypes.NameIdentifier, _userId.ToString());

        var issued = await CreateIssuer().IssueAsync(_userId, sessionId, TestToken);

        Guid.TryParse(new JsonWebToken(issued.Value).GetClaim("sid").Value, out var parsed).ShouldBeTrue();
        parsed.ShouldBe(sessionId);
    }

    [Fact]
    public async Task AnIssuedToken_StillCarriesTheAccountsOwnClaims()
    {
        GivenTheAccountHolds(ClaimTypes.NameIdentifier, _userId.ToString());

        var issued = await CreateIssuer().IssueAsync(_userId, Guid.CreateVersion7(), TestToken);

        new JsonWebToken(issued.Value).GetClaim(ClaimTypes.NameIdentifier).Value.ShouldBe(_userId.ToString());
    }

    [Fact]
    public async Task EveryTokenOfASession_CarriesTheSessionsSignInTime_NotItsOwnIssueTime()
    {
        var sessionId = Guid.CreateVersion7();
        var signedInAt = _clock.GetUtcNow();
        GivenTheAccountHolds(ClaimTypes.NameIdentifier, _userId.ToString());
        GivenTheSession(sessionId, signedInAt);

        _clock.Advance(TimeSpan.FromHours(1));
        var issued = await CreateIssuer().IssueAsync(_userId, sessionId, TestToken);

        var token = new JsonWebToken(issued.Value);
        token.GetPayloadValue<long>(JwtRegisteredClaimNames.AuthTime).ShouldBe(signedInAt.ToUnixTimeSeconds());
        token.IssuedAt.ShouldBe(_clock.GetUtcNow().UtcDateTime, TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task IssuingForASessionThatDoesNotExist_IsRefusedLoudly()
    {
        var sessionId = Guid.CreateVersion7();
        GivenTheAccountHolds(ClaimTypes.NameIdentifier, _userId.ToString());
        _families.FindCreatedAtAsync(_userId, sessionId, Arg.Any<CancellationToken>()).Returns((DateTimeOffset?)null);

        await Should.ThrowAsync<InvalidOperationException>(
            () => CreateIssuer().IssueAsync(_userId, sessionId, TestToken));

        GivenTheSession(sessionId, _clock.GetUtcNow());
        (await CreateIssuer().IssueAsync(_userId, sessionId, TestToken)).Value.ShouldNotBeNullOrEmpty();
    }

    [Fact]
    public async Task AnIssuedToken_CarriesTheStampsFingerprint_NeverTheStampItself()
    {
        GivenTheAccountHolds(ClaimTypes.NameIdentifier, _userId.ToString());

        var issued = await CreateIssuer().IssueAsync(_userId, Guid.CreateVersion7(), TestToken);

        var token = new JsonWebToken(issued.Value);
        token.TryGetClaim(SecurityStampVerifier.StampClaimType, out _).ShouldBeFalse(
            "Whoever reads the access token, a script injected in the page for instance, must not learn the stamp.");
        token.GetClaim(SecurityStampVerifier.FingerprintClaimType).Value.ShouldBe(SecurityStampVerifier.FingerprintOf(_stamp));
    }

    [Fact]
    public async Task IssuingForAnAccountWithoutAStamp_IsRefusedLoudly()
    {
        GivenTheAccountHolds(ClaimTypes.NameIdentifier, _userId.ToString());
        _directory.GenerateClaimsAsync(Arg.Any<AppUser>(), Arg.Any<CancellationToken>())
            .Returns([new Claim(ClaimTypes.NameIdentifier, _userId.ToString())]);

        await Should.ThrowAsync<InvalidOperationException>(
            () => CreateIssuer().IssueAsync(_userId, Guid.CreateVersion7(), TestToken));
    }

    [Fact]
    public async Task IssuingForAnAccountThatDoesNotExist_IsRefusedLoudly()
    {
        _directory.FindByIdAsync(_userId, Arg.Any<CancellationToken>()).Returns((AppUser?)null);

        await Should.ThrowAsync<InvalidOperationException>(
            () => CreateIssuer().IssueAsync(_userId, Guid.CreateVersion7(), TestToken));
    }

    private void GivenTheSession(Guid sessionId, DateTimeOffset signedInAt) =>
        _families.FindCreatedAtAsync(_userId, sessionId, Arg.Any<CancellationToken>()).Returns(signedInAt);

    private void GivenTheAccountHolds(string claimType, string value)
    {
        _directory.FindByIdAsync(_userId, Arg.Any<CancellationToken>())
            .Returns(new AppUser { Id = _userId, UserName = "someone", Email = "someone@example.com" });

        _directory.GenerateClaimsAsync(Arg.Any<AppUser>(), Arg.Any<CancellationToken>())
            .Returns([new Claim(claimType, value), new Claim(SecurityStampVerifier.StampClaimType, _stamp)]);
    }

    private AccessTokenIssuer CreateIssuer() =>
        new(
            _directory,
            _families,
            new OptionsWrapper<JwtOptions>(new JwtOptions
            {
                Key = "unit-tests-signing-key-0123456789-abcdefghij",
                Issuer = "https://localhost/app-template",
                Audience = "app-template-api",
                AccessTokenLifetimeInMinutes = 15,
            }),
            _clock);
}
