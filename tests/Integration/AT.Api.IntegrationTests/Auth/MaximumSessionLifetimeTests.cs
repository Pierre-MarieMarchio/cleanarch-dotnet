using System.Globalization;
using System.Net.Http.Json;
using AppTemplate.Api.Features.Auth.Contracts.Requests;
using AppTemplate.Api.IntegrationTests.Infrastructure;
using AppTemplate.Infrastructure.Auth.Features.Sessions.Configuration.Options;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Shouldly;
using Xunit;

namespace AppTemplate.Api.IntegrationTests.Auth;

public sealed class MaximumSessionLifetimeTests(ApiFixture fixture) : IntegrationTestBase(fixture)
{
    private const int _maximumSessionLifetimeInDays = 10;

    [Fact]
    public async Task ASessionWithinItsBound_StillRotates_AndItsGrantEndsWithTheSession()
    {
        var signedInAt = Clock.GetUtcNow();
        var (_, _, session) = await SignInAsync();
        using var host = BoundedHost(out var clock);
        using var client = host.CreateClient();

        clock.AdjustTime(signedInAt.AddDays(6));
        var rotated = await SessionTestSupport.RefreshAsync(client, session.Tokens.RefreshToken, TestToken);

        rotated.RefreshTokenExpiresAt.ShouldBe(
            signedInAt.AddDays(_maximumSessionLifetimeInDays),
            TimeSpan.FromSeconds(1),
            "a full lifetime would outlive the session, and the browser cookie copies this expiry.");
    }

    [Fact]
    public async Task ASessionPastItsBound_IsRefusedAsAnExpiredGrantIs_AndEndsNoOtherSession()
    {
        var signedInAt = Clock.GetUtcNow();
        var (client, user, session) = await SignInAsync();
        Clock.AdjustTime(signedInAt.AddDays(6));
        var slid = await SessionTestSupport.RefreshAsync(client, session.Tokens.RefreshToken, TestToken);
        var other = await LoginAsync(client, user);
        using var host = BoundedHost(out var clock);
        using var bounded = host.CreateClient();

        clock.AdjustTime(signedInAt.AddDays(_maximumSessionLifetimeInDays + 1));
        var unknown = await ReadProblemForRefreshAsync(bounded, "a-token-nobody-ever-issued");
        var refused = await ReadProblemForRefreshAsync(bounded, slid.RefreshToken);

        refused.Status.ShouldBe(401);
        refused.Code.ShouldBe(unknown.Code);
        refused.Detail.ShouldBe(unknown.Detail);
        (await SessionTestSupport.RefreshAsync(bounded, other.RefreshToken, TestToken)).RefreshToken.ShouldNotBeNullOrWhiteSpace(
            "a session that ran its course is no theft: unlike a replay, it ends no other session of the account.");
    }

    private WebApplicationFactory<Program> BoundedHost(out FakeTimeProvider clock)
    {
        var host = Fixture.Factory.WithWebHostBuilder(builder => builder.UseSetting(
            $"{RefreshTokenOptions.SectionName}:{nameof(RefreshTokenOptions.MaximumSessionLifetimeInDays)}",
            _maximumSessionLifetimeInDays.ToString(CultureInfo.InvariantCulture)));

        clock = host.Services.GetRequiredService<FakeTimeProvider>();
        clock.AdjustTime(Clock.GetUtcNow());

        return host;
    }

    private static async Task<ProblemResponse> ReadProblemForRefreshAsync(HttpClient client, string refreshToken)
    {
        using var response = await client.PostAsJsonAsync(
            $"{AuthRoute}/refresh",
            new RefreshAccessTokenRequest(refreshToken),
            TestToken);

        return await ApiJson.ReadProblemAsync(response, TestToken);
    }
}
