using AppTemplate.Application.Auth.Features.Accounts.Ports.Accounts;
using AppTemplate.Application.Auth.Features.Sessions.Ports.SessionTokens;
using AppTemplate.Infrastructure.Auth.IntegrationTests.Fixtures;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace AppTemplate.Infrastructure.Auth.IntegrationTests.Features.Sessions.Adapters.Services;

public sealed class SessionStartTests(GrantTableFixture fixture) : IClassFixture<GrantTableFixture>
{
    private static CancellationToken TestToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AHostComposingOnlyTheAccountsHalf_RefusesToStartASession_BeforeWritingAGrant()
    {
        var user = await fixture.CreateUserAsync(TestToken);
        await using var request = fixture.Services.CreateAsyncScope();

        var refusal = await Should.ThrowAsync<NotSupportedException>(() => request.ServiceProvider
            .GetRequiredService<ISessionTokensService>()
            .StartSessionAsync(new AccountIdentity(user.Id, "someone@example.test", TwoFactorEnabled: false), SessionClient.Unknown, TestToken));

        refusal.Message.ShouldContain(
            nameof(AuthModule.AddSessionTokens),
            customMessage: "every sign-in starts its session here, so a host that composes no signing key must refuse it here");
        (await fixture.CountLiveGrantsAsync(user.Id, TestToken)).ShouldBe(
            0,
            "a refused sign-in must leave no session behind for GET /sessions to list");
    }
}
