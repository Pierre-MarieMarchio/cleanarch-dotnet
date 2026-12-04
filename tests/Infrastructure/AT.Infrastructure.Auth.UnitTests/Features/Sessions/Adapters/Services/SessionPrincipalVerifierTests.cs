using System.Security.Claims;
using AppTemplate.Infrastructure.Auth.Common.Identity;
using AppTemplate.Infrastructure.Auth.Features.Sessions.Access.Tables;
using AppTemplate.Infrastructure.Auth.Features.Sessions.Adapters.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using NSubstitute;
using Shouldly;
using Xunit;

namespace AppTemplate.Infrastructure.Auth.UnitTests.Features.Sessions.Adapters.Services;

public sealed class SessionPrincipalVerifierTests : IDisposable
{
    private static readonly Guid _userId = Guid.CreateVersion7();
    private static readonly string _stamp = Guid.CreateVersion7().ToString("N");
    private static readonly Guid _sessionId = Guid.CreateVersion7();

    private readonly IUserSecurityStampStore<AppUser> _store = Substitute.For<IUserSecurityStampStore<AppUser>>();
    private readonly IRefreshTokenFamilyTable _families = Substitute.For<IRefreshTokenFamilyTable>();
    private readonly UserManager<AppUser> _userManager;
    private readonly SessionPrincipalVerifier _verifier;

    private static CancellationToken TestToken => TestContext.Current.CancellationToken;

    public SessionPrincipalVerifierTests()
    {
        _userManager = new UserManager<AppUser>(
            _store,
            new OptionsWrapper<IdentityOptions>(new IdentityOptions()),
            Substitute.For<IPasswordHasher<AppUser>>(),
            [],
            [],
            new UpperInvariantLookupNormalizer(),
            new IdentityErrorDescriber(),
            Substitute.For<IServiceProvider>(),
            NullLogger<UserManager<AppUser>>.Instance);

        var user = new AppUser { Id = _userId, UserName = "someone" };
        _store.FindByIdAsync(_userId.ToString(), Arg.Any<CancellationToken>()).Returns(user);
        _store.GetSecurityStampAsync(user, Arg.Any<CancellationToken>()).Returns(_stamp);

        _families.IsLiveAsync(_userId, _sessionId, Arg.Any<CancellationToken>()).Returns(true);

        _verifier = new SessionPrincipalVerifier(new SecurityStampVerifier(_userManager), _families);
    }

    public void Dispose() => _userManager.Dispose();

    [Fact]
    public async Task APrincipalOfTheCurrentStampAndASession_IsAccepted() =>
        (await _verifier.RejectionOfAsync(Principal(), TestToken)).ShouldBeNull();

    [Fact]
    public async Task APrincipalWithoutClaims_IsRefused() =>
        (await _verifier.RejectionOfAsync(new ClaimsPrincipal(new ClaimsIdentity()), TestToken))
            .ShouldBe("This token carries no claims.");

    [Fact]
    public async Task APrincipalWithoutAStampFingerprint_IsRefused() =>
        (await _verifier.RejectionOfAsync(Principal(without: SecurityStampVerifier.FingerprintClaimType), TestToken))
            .ShouldBe("This token carries no security stamp fingerprint.");

    [Fact]
    public async Task APrincipalWithoutASession_IsRefused() =>
        (await _verifier.RejectionOfAsync(Principal(without: JwtRegisteredClaimNames.Sid), TestToken))
            .ShouldBe("This token carries no session.");

    [Fact]
    public async Task APrincipalOfAStampSinceRotated_IsRefused() =>
        (await _verifier.RejectionOfAsync(Principal(stamp: Guid.CreateVersion7().ToString("N")), TestToken))
            .ShouldBe("This token's security stamp is no longer valid.");

    [Fact]
    public async Task APrincipalOfAnEndedSession_IsRefused_ThoughItsStampIsCurrent()
    {
        _families.IsLiveAsync(_userId, _sessionId, Arg.Any<CancellationToken>()).Returns(false);

        (await _verifier.RejectionOfAsync(Principal(), TestToken)).ShouldBe("This token's session has ended.");
    }

    [Fact]
    public async Task APrincipalWithoutAnAccount_IsRefused() =>
        (await _verifier.RejectionOfAsync(Principal(without: ClaimTypes.NameIdentifier), TestToken))
            .ShouldBe("This token names no account.");

    private static ClaimsPrincipal Principal(string? without = null, string? stamp = null)
    {
        Claim[] claims =
        [
            new(ClaimTypes.NameIdentifier, _userId.ToString()),
            new(SecurityStampVerifier.FingerprintClaimType, SecurityStampVerifier.FingerprintOf(stamp ?? _stamp)),
            new(JwtRegisteredClaimNames.Sid, _sessionId.ToString()),
        ];

        return new ClaimsPrincipal(new ClaimsIdentity(claims.Where(claim => claim.Type != without), "Bearer"));
    }
}
