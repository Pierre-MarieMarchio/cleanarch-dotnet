using AppTemplate.Infrastructure.Auth.Features.Sessions.Adapters.Services;
using Shouldly;
using Xunit;

namespace AppTemplate.Infrastructure.Auth.UnitTests.Features.Sessions.Adapters.Services;

public sealed class SecurityStampVerifierTests
{
    private static readonly string _stamp = Guid.CreateVersion7().ToString("N");

    [Fact]
    public void AFingerprint_MatchesTheStampItWasTakenFrom_AndNoOther()
    {
        string fingerprint = SecurityStampVerifier.FingerprintOf(_stamp);

        SecurityStampVerifier.Matches(fingerprint, _stamp).ShouldBeTrue();
        SecurityStampVerifier.Matches(fingerprint, Guid.CreateVersion7().ToString("N")).ShouldBeFalse();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not base64url!")]
    [InlineData("c2hvcnQ")]
    public void AMissingOrMalformedFingerprint_MatchesNothing(string? fingerprint) =>
        SecurityStampVerifier.Matches(fingerprint, _stamp).ShouldBeFalse();

    [Fact]
    public void AFingerprintCarriedWithExtraBytes_MatchesNothing() =>
        SecurityStampVerifier.Matches(SecurityStampVerifier.FingerprintOf(_stamp) + "AAAA", _stamp).ShouldBeFalse();
}
