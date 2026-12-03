using System.Security.Claims;
using AppTemplate.Application.Auth.Features.SecurityEvents.Ports.SecurityEventLog;
using AppTemplate.Application.Auth.Features.Sessions.Ports.AccessTokens;
using AppTemplate.Application.Auth.Features.Sessions.Ports.SessionTokens;
using AppTemplate.Infrastructure.Auth.Common.Contexts;
using AppTemplate.Infrastructure.Auth.Common.Identity;
using AppTemplate.Infrastructure.Auth.Features.Sessions.Access.Tables;
using AppTemplate.Infrastructure.Auth.Features.Sessions.Adapters.Services;
using AppTemplate.Infrastructure.Auth.Features.Sessions.Configuration.Options;
using AppTemplate.Infrastructure.Auth.IntegrationTests.Fixtures;
using AppTemplate.Infrastructure.Core.Common.Saving;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Shouldly;
using Xunit;

namespace AppTemplate.Infrastructure.Auth.IntegrationTests.Features.Sessions.Adapters.Services;

public sealed class RefreshTokenRotationTests(GrantTableFixture fixture) : IClassFixture<GrantTableFixture>
{
    private static CancellationToken TestToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task TwoSimultaneousPresentationsOfTheSameToken_RotateItExactlyOnce()
    {
        var user = await fixture.CreateUserAsync(TestToken);
        var issued = await IssueAsync(user.Id);

        var rendezvous = new Rendezvous(participants: 2);

        var rotations = await Task.WhenAll(
            PresentAsync(issued.Value, rendezvous),
            PresentAsync(issued.Value, rendezvous));

        rotations.Count(rotation => rotation.Succeeded).ShouldBe(
            1,
            "a refresh token is single-use: of two simultaneous presentations exactly one may be " +
            "issued a successor. Two winners means two live chains from one stolen token.");

        var refused = rotations.Single(rotation => !rotation.Succeeded);
        refused.Token.ShouldBeNull();
        refused.UserId.ShouldBeNull();
    }

    [Fact]
    public async Task PresentingAConsumedToken_FailsAndRevokesTheWholeFamily()
    {
        var user = await fixture.CreateUserAsync(TestToken);
        var first = await IssueAsync(user.Id);

        var rotated = await PresentAsync(first.Value);
        rotated.Succeeded.ShouldBeTrue();

        (await fixture.CountLiveGrantsAsync(user.Id, TestToken)).ShouldBe(1);

        var replayed = await PresentAsync(first.Value);

        replayed.Succeeded.ShouldBeFalse();
        (await fixture.CountLiveGrantsAsync(user.Id, TestToken)).ShouldBe(
            0,
            "presenting a consumed token is either a replay or a leak, so every grant for that " +
            "account goes — otherwise whoever stole it keeps the successor they were issued.");
    }

    [Fact]
    public async Task AnUnknownToken_IsRejectedAndTouchesNothing()
    {
        var user = await fixture.CreateUserAsync(TestToken);
        await IssueAsync(user.Id);

        var rotation = await PresentAsync("a-token-nobody-ever-issued");

        rotation.Succeeded.ShouldBeFalse();
        (await fixture.CountLiveGrantsAsync(user.Id, TestToken)).ShouldBe(1);
    }

    [Fact]
    public async Task ARotation_KeepsThePresentedTokensSession()
    {
        var user = await fixture.CreateUserAsync(TestToken);
        var issued = await IssueAsync(user.Id);

        var rotated = await PresentAsync(issued.Value);

        rotated.Succeeded.ShouldBeTrue();
        rotated.Token!.SessionId.ShouldBe(issued.SessionId);
    }

    [Fact]
    public async Task ARotation_NeverReadsTheAccount()
    {
        var user = await fixture.CreateUserAsync(TestToken);
        var issued = await IssueAsync(user.Id);
        var directory = Substitute.For<IAppUserDirectory>();

        await using var services = fixture.ComposeWith(adjust => adjust.AddScoped(_ => directory));
        await using var request = services.CreateAsyncScope();

        var rotated = await request.ServiceProvider
            .GetRequiredService<ISessionTokensService>()
            .RotateRefreshTokenAsync(issued.Value, SessionClient.Unknown, TestToken);

        rotated.Succeeded.ShouldBeTrue();
        directory.ReceivedCalls().ShouldBeEmpty(
            "the use case already asks whether the account may sign in, and a deleted account takes " +
            "its grants with it: a second read here would only load the account twice per refresh.");
    }

    [Fact]
    public async Task ATokensOfAnEndedSession_AreRefusedWithoutTouchingTheOtherSessions()
    {
        var user = await fixture.CreateUserAsync(TestToken);
        var ended = await IssueAsync(user.Id);
        var spared = await IssueAsync(user.Id);

        await using (var scope = fixture.Services.CreateAsyncScope())
        {
            await CreateGrants(scope.ServiceProvider)
                .RevokeRefreshTokenAsync(ended.Value, TestToken);
        }

        var presented = await PresentAsync(ended.Value);

        presented.Succeeded.ShouldBeFalse();
        (await fixture.CountLiveGrantsAsync(user.Id, TestToken)).ShouldBe(
            1,
            "ending one session must not be answered as a replay, which would end every session of " +
            "the account — the spared one included.");
        (await fixture.CountLiveSessionsAsync(user.Id, TestToken)).ShouldBe(1);
    }

    [Fact]
    public async Task EndingEverySessionButOne_LeavesThatOnesGrantLive()
    {
        var user = await fixture.CreateUserAsync(TestToken);
        var spared = await IssueAsync(user.Id);
        await IssueAsync(user.Id);

        await using (var scope = fixture.Services.CreateAsyncScope())
        {
            await CreateGrants(scope.ServiceProvider)
                .RevokeAllRefreshTokensAsync(user.Id, spared.SessionId, TestToken);
        }

        (await fixture.CountLiveGrantsAsync(user.Id, TestToken)).ShouldBe(1);
        (await fixture.CountLiveSessionsAsync(user.Id, TestToken)).ShouldBe(
            1,
            "the session the sweep spares must still be usable, which a live grant alone does not " +
            "prove: a revoked family serves none of its grants.");
    }

    [Fact]
    public async Task ASaveThatFailsAfterTheConsumption_LeavesThePresentedTokenRotatable()
    {
        var user = await fixture.CreateUserAsync(TestToken);
        var issued = await IssueAsync(user.Id);
        var log = Substitute.For<ISecurityEventLog>();
        var fault = new OneTimeFault(FaultPoint.BeforeTheSuccessorsInsert, transient: false);

        await using (var failing = fixture.ComposeWith(fault.Interceptors))
        {
            await Should.ThrowAsync<Exception>(() => PresentThroughAsync(failing, issued.Value, log));
        }

        fault.Fired.ShouldBeTrue();

        var retried = await PresentThroughAsync(fixture.Services, issued.Value, log);

        retried.Succeeded.ShouldBeTrue(
            "the failed attempt issued no successor, so it must not have consumed the grant either.");
        await log.DidNotReceiveWithAnyArgs().RecordAsync(default!);
        (await fixture.CountLiveGrantsAsync(user.Id, TestToken)).ShouldBe(1);
    }

    [Theory]
    [InlineData(FaultPoint.AfterTheConsumption)]
    [InlineData(FaultPoint.BeforeTheSuccessorsInsert)]
    [InlineData(FaultPoint.AfterTheCommit)]
    public async Task ATransientFailureDuringARotation_IsRetriedWithoutAFalseReplay(FaultPoint point)
    {
        var user = await fixture.CreateUserAsync(TestToken);
        var issued = await IssueAsync(user.Id);
        var log = Substitute.For<ISecurityEventLog>();
        var fault = new OneTimeFault(point, transient: true);

        RefreshTokenRotation rotation;

        await using (var failing = fixture.ComposeWith(fault.Interceptors))
        {
            rotation = await PresentThroughAsync(failing, issued.Value, log);
        }

        fault.Fired.ShouldBeTrue();
        rotation.Succeeded.ShouldBeTrue();
        await log.DidNotReceiveWithAnyArgs().RecordAsync(default!);
        (await fixture.CountLiveGrantsAsync(user.Id, TestToken)).ShouldBe(
            1,
            "exactly one successor: the retry neither lost the one it staged nor inserted it twice.");
    }

    [Fact]
    public async Task AnAccessToken_IsIssuedOnlyForASessionTheAccountItselfStarted()
    {
        var owner = await fixture.CreateUserAsync(TestToken);
        var stranger = await fixture.CreateUserAsync(TestToken);
        var session = await IssueAsync(owner.Id);

        (await IssueAccessTokenAsync(owner, session.SessionId)).Value.ShouldNotBeNullOrEmpty();

        await Should.ThrowAsync<InvalidOperationException>(() => IssueAccessTokenAsync(stranger, session.SessionId));
        await Should.ThrowAsync<InvalidOperationException>(() => IssueAccessTokenAsync(owner, Guid.CreateVersion7()));
    }

    private async Task<IssuedAccessToken> IssueAccessTokenAsync(AppUser user, Guid sessionId)
    {
        await using var scope = fixture.Services.CreateAsyncScope();

        var directory = Substitute.For<IAppUserDirectory>();
        directory.FindByIdAsync(user.Id, Arg.Any<CancellationToken>()).Returns(user);
        directory.GenerateClaimsAsync(user, Arg.Any<CancellationToken>())
            .Returns([new Claim(SecurityStampVerifier.StampClaimType, user.SecurityStamp!)]);

        var options = new JwtOptions
        {
            Key = "integration-tests-signing-key-0123456789abcdef",
            Issuer = "https://localhost/app-template",
            Audience = "app-template-api",
        };

        return await new AccessTokenIssuer(
                directory,
                scope.ServiceProvider.GetRequiredService<IRefreshTokenFamilyTable>(),
                new OptionsWrapper<JwtOptions>(options),
                scope.ServiceProvider.GetRequiredService<TimeProvider>())
            .IssueAsync(user.Id, sessionId, TestToken);
    }

    private async Task<IssuedRefreshToken> IssueAsync(Guid userId)
    {
        await using var scope = fixture.Services.CreateAsyncScope();

        return await CreateGrants(scope.ServiceProvider)
            .IssueRefreshTokenAsync(
                userId,
                Guid.CreateVersion7(),
                scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow(),
                SessionClient.Unknown,
                TestToken);
    }

    private async Task<RefreshTokenRotation> PresentAsync(
        string presentedToken,
        Rendezvous? rendezvous = null)
    {
        await using var scope = fixture.Services.CreateAsyncScope();

        var table = scope.ServiceProvider.GetRequiredService<IRefreshTokenTable>();

        return await CreateGrants(scope.ServiceProvider, table: new RendezvousBeforeTheRotation(table, rendezvous))
            .RotateRefreshTokenAsync(presentedToken, SessionClient.Unknown, TestToken);
    }

    private static async Task<RefreshTokenRotation> PresentThroughAsync(
        IServiceProvider services,
        string presentedToken,
        ISecurityEventLog log)
    {
        await using var scope = services.CreateAsyncScope();

        return await CreateGrants(scope.ServiceProvider, log)
            .RotateRefreshTokenAsync(presentedToken, SessionClient.Unknown, TestToken);
    }

    private static SessionTokensService CreateGrants(
        IServiceProvider scoped,
        ISecurityEventLog? log = null,
        IRefreshTokenTable? table = null) =>
        new(
            table ?? scoped.GetRequiredService<IRefreshTokenTable>(),
            scoped.GetRequiredService<IRefreshTokenFamilyTable>(),
            Substitute.For<IFirstAccessTokenIssuer>(),
            Substitute.For<IAppUserDirectory>(),
            scoped.GetRequiredService<IContextUnitOfWork<AuthDbContext>>(),
            scoped.GetRequiredService<AuthDbContext>(),
            scoped.GetRequiredService<TimeProvider>(),
            new FixedLanguage("en"),
            new OptionsWrapper<RefreshTokenOptions>(new RefreshTokenOptions()),
            log ?? Substitute.For<ISecurityEventLog>(),
            NullLogger<SessionTokensService>.Instance);

    private sealed class RendezvousBeforeTheRotation(IRefreshTokenTable inner, Rendezvous? rendezvous) : IRefreshTokenTable
    {
        public void Add(Guid userId, Guid familyId, string tokenHash, DateTimeOffset createdAt, DateTimeOffset expiresAt) =>
            inner.Add(userId, familyId, tokenHash, createdAt, expiresAt);

        public async Task<RefreshTokenGrant?> FindAsync(string tokenHash, CancellationToken cancellationToken = default)
        {
            var grant = await inner.FindAsync(tokenHash, cancellationToken);

            if (rendezvous is not null)
            {
                await rendezvous.ArriveAsync(cancellationToken);
            }

            return grant;
        }

        public Task<bool> TryRotateAsync(
            string presentedTokenHash,
            string replacementTokenHash,
            DateTimeOffset now,
            DateTimeOffset replacementExpiresAt,
            CancellationToken cancellationToken = default) =>
            inner.TryRotateAsync(presentedTokenHash, replacementTokenHash, now, replacementExpiresAt, cancellationToken);

        public Task<int> PurgeExpiredAsync(DateTimeOffset cutoff, CancellationToken cancellationToken = default) =>
            inner.PurgeExpiredAsync(cutoff, cancellationToken);
    }
}
