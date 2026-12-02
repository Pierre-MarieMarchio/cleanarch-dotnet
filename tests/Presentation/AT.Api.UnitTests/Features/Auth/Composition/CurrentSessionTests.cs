using System.Globalization;
using System.Security.Claims;
using AppTemplate.Api.Features.Auth.Composition;
using Microsoft.AspNetCore.Http;
using Shouldly;
using Xunit;

namespace AppTemplate.Api.UnitTests.Features.Auth.Composition;

public sealed class CurrentSessionTests
{
    private static readonly DateTimeOffset _signedInAt = new(2026, 8, 3, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void ATokenCarryingAuthTime_AnswersTheSignInOfItsSession()
    {
        var session = SessionOf(
            new Claim("sid", Guid.CreateVersion7().ToString()),
            new Claim("auth_time", _signedInAt.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture)));

        session.AuthenticatedAt.ShouldBe(_signedInAt);
    }

    [Fact]
    public void ATokenIssuedWithoutAuthTime_AnswersNoSignIn_EvenThoughItCarriesIat()
    {
        var session = SessionOf(
            new Claim("sid", Guid.CreateVersion7().ToString()),
            new Claim("iat", _signedInAt.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture)));

        session.AuthenticatedAt.ShouldBeNull();
    }

    private static CurrentSession SessionOf(params Claim[] claims) =>
        new(new HttpContextAccessor
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "Bearer")) },
        });
}
