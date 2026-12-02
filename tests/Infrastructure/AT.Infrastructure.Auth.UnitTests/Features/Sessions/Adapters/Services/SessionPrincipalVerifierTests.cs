using System.Security.Claims;
using AppTemplate.Infrastructure.Auth.Features.Accounts.Rows.Models;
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

    private readonly IUserSecurityStampStore<AppUser> _store = Substitute.For<IUserSecurityStampStore<AppUser>>();
    private readonly UserManager<AppUser> _userManager;
    private readonly SessionPrincipalVerifier _verifier;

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

        _verifier = new SessionPrincipalVerifier(new SecurityStampVerifier(_userManager));
    }

    public void Dispose() => _userManager.Dispose();

    [Fact]
    public async Task APrincipalOfTheCurrentStampAndASession_IsAccepted() =>
        (await _verifier.RejectionOfAsync(Principal())).ShouldBeNull();

    [Fact]
    public async Task APrincipalWithoutClaims_IsRefused() =>
        (await _verifier.RejectionOfAsync(new ClaimsPrincipal(new ClaimsIdentity()))).ShouldBe("This token carries no claims.");

    [Fact]
    public async Task APrincipalWithoutAStampFingerprint_IsRefused() =>
        (await _verifier.RejectionOfAsync(Principal(without: SecurityStampVerifier.FingerprintClaimType)))
            .ShouldBe("This token carries no security stamp fingerprint.");

    [Fact]
    public async Task APrincipalWithoutASession_IsRefused() =>
        (await _verifier.RejectionOfAsync(Principal(without: JwtRegisteredClaimNames.Sid)))
            .ShouldBe("This token carries no session.");

    [Fact]
    public async Task APrincipalOfAStampSinceRotated_IsRefused() =>
        (await _verifier.RejectionOfAsync(Principal(stamp: Guid.CreateVersion7().ToString("N"))))
            .ShouldBe("This token's security stamp is no longer valid.");

    private static ClaimsPrincipal Principal(string? without = null, string? stamp = null)
    {
        Claim[] claims =
        [
            new(ClaimTypes.NameIdentifier, _userId.ToString()),
            new(SecurityStampVerifier.FingerprintClaimType, SecurityStampVerifier.FingerprintOf(stamp ?? _stamp)),
            new(JwtRegisteredClaimNames.Sid, Guid.CreateVersion7().ToString()),
        ];

        return new ClaimsPrincipal(new ClaimsIdentity(claims.Where(claim => claim.Type != without), "Bearer"));
    }
}
