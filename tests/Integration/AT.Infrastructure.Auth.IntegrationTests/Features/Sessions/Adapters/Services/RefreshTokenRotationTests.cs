using System.Security.Claims;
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
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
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
        refused.IsReplay.ShouldBeTrue("the loser presented a token the winner had just consumed.");
    }

    [Fact]
    public async Task PresentingAConsumedToken_IsReportedAsAReplayOfItsAccount()
    {
        var user = await fixture.CreateUserAsync(TestToken);
        var first = await IssueAsync(user.Id);

        (await PresentAsync(first.Value)).Succeeded.ShouldBeTrue();

        var replayed = await PresentAsync(first.Value);

        replayed.Succeeded.ShouldBeFalse();
        replayed.IsReplay.ShouldBeTrue();
        replayed.UserId.ShouldBe(user.Id);
        (await fixture.CountLiveGrantsAsync(user.Id, TestToken)).ShouldBe(
            1,
            "what a replay costs the account is the use case's decision: the rotation only reports it.");
    }

    [Fact]
    public async Task AnUnknownToken_IsRejectedAndTouchesNothing()
    {
        var user = await fixture.CreateUserAsync(TestToken);
        await IssueAsync(user.Id);

        var rotation = await PresentAsync("a-token-nobody-ever-issued");

        rotation.Succeeded.ShouldBeFalse();
        rotation.IsReplay.ShouldBeFalse();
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
        await IssueAsync(user.Id);

        await using (var scope = fixture.Services.CreateAsyncScope())
        {
            await CreateGrants(scope.ServiceProvider)
                .RevokeRefreshTokenAsync(ended.Value, TestToken);
        }

        var presented = await PresentAsync(ended.Value);

        presented.Succeeded.ShouldBeFalse();
        presented.IsReplay.ShouldBeFalse(
            "ending one session must not be answered as a replay, which would end every session of " +
            "the account — the spared one included.");
        (await fixture.CountLiveGrantsAsync(user.Id, TestToken)).ShouldBe(1);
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
        var fault = new OneTimeFault(FaultPoint.BeforeTheSuccessorsInsert, transient: false);

        await using (var failing = fixture.ComposeWith(fault.Interceptors))
        {
            await Should.ThrowAsync<Exception>(() => PresentThroughAsync(failing, issued.Value));
        }

        fault.Fired.ShouldBeTrue();

        var retried = await PresentThroughAsync(fixture.Services, issued.Value);

        retried.Succeeded.ShouldBeTrue(
            "the failed attempt issued no successor, so it must not have consumed the grant either.");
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
        var fault = new OneTimeFault(point, transient: true);

        RefreshTokenRotation rotation;

        await using (var failing = fixture.ComposeWith(fault.Interceptors))
        {
            rotation = await PresentThroughAsync(failing, issued.Value);
        }

        fault.Fired.ShouldBeTrue();
        rotation.Succeeded.ShouldBeTrue();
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

    [Fact]
    public async Task WithoutAMaximumSessionLifetime_ASessionRefreshedWithinItsLifetime_NeverEnds()
    {
        var user = await fixture.CreateUserAsync(TestToken);
        var clock = StartClock();
        var unbounded = new RefreshTokenOptions();
        var token = await IssueAsync(user.Id, clock, unbounded);

        for (int refresh = 0; refresh < 10; refresh++)
        {
            clock.Advance(TimeSpan.FromDays(unbounded.LifetimeInDays - 1));

            var rotated = await PresentAsync(token.Value, clock, unbounded);

            rotated.Succeeded.ShouldBeTrue("the default keeps the sliding session: no bound counts from the sign-in.");
            rotated.Token!.ExpiresAt.ShouldBe(clock.GetUtcNow().AddDays(unbounded.LifetimeInDays));
            token = rotated.Token;
        }
    }

    [Fact]
    public async Task WithinTheMaximumSessionLifetime_ASessionRotates_AndItsGrantEndsWithTheSession()
    {
        var user = await fixture.CreateUserAsync(TestToken);
        var clock = StartClock();
        var signedInAt = clock.GetUtcNow();
        var bounded = new RefreshTokenOptions { LifetimeInDays = 7, MaximumSessionLifetimeInDays = 10 };
        var issued = await IssueAsync(user.Id, clock, bounded);

        clock.Advance(TimeSpan.FromDays(6));
        var rotated = await PresentAsync(issued.Value, clock, bounded);

        rotated.Succeeded.ShouldBeTrue();
        rotated.Token!.ExpiresAt.ShouldBe(
            signedInAt.AddDays(10),
            "a full lifetime would outlive the session: the grant, and the browser cookie that copies its expiry, end with it.");
    }

    [Fact]
    public async Task PastTheMaximumSessionLifetime_AnUnexpiredGrantIsRejected_WithoutEndingAnySession()
    {
        var user = await fixture.CreateUserAsync(TestToken);
        var clock = StartClock();
        var unbounded = new RefreshTokenOptions { LifetimeInDays = 7 };
        var issued = await IssueAsync(user.Id, clock, unbounded);
        await IssueAsync(user.Id, clock, unbounded);
        clock.Advance(TimeSpan.FromDays(6));
        var slid = (await PresentAsync(issued.Value, clock, unbounded)).Token!;

        clock.Advance(TimeSpan.FromDays(5));
        var bounded = new RefreshTokenOptions { LifetimeInDays = 7, MaximumSessionLifetimeInDays = 10 };
        var refused = await PresentAsync(slid.Value, clock, bounded);

        refused.Succeeded.ShouldBeFalse("the session began eleven days ago, past its ten-day bound, though its grant is live.");
        refused.IsReplay.ShouldBeFalse("a session that ran its course is no sign of theft.");
        refused.Token.ShouldBeNull();
        (await fixture.CountLiveGrantsAsync(user.Id, TestToken)).ShouldBe(
            2,
            "an ended session is refused as an expired grant is, and revokes nothing, the other session's included.");
        (await PresentAsync(slid.Value, clock, unbounded)).Succeeded.ShouldBeTrue(
            "the refusal consumed nothing: without the bound, the same grant still rotates.");
    }

    private static FakeTimeProvider StartClock()
    {
        var now = DateTimeOffset.UtcNow;

        return new FakeTimeProvider(new DateTimeOffset(now.Ticks - (now.Ticks % TimeSpan.TicksPerMillisecond), TimeSpan.Zero));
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

    private async Task<IssuedRefreshToken> IssueAsync(
        Guid userId,
        TimeProvider? clock = null,
        RefreshTokenOptions? options = null)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        var now = clock ?? scope.ServiceProvider.GetRequiredService<TimeProvider>();

        return await CreateIssuer(scope.ServiceProvider, clock: now, options: options)
            .IssueRefreshTokenAsync(
                userId,
                Guid.CreateVersion7(),
                now.GetUtcNow(),
                SessionClient.Unknown,
                TestToken);
    }

    private async Task<RefreshTokenRotation> PresentAsync(
        string presentedToken,
        TimeProvider clock,
        RefreshTokenOptions options)
    {
        await using var scope = fixture.Services.CreateAsyncScope();

        return await new SessionTokensService(
                CreateIssuer(scope.ServiceProvider, clock: clock, options: options),
                CreateRotation(scope.ServiceProvider, clock: clock, options: options))
            .RotateRefreshTokenAsync(presentedToken, SessionClient.Unknown, TestToken);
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
        string presentedToken)
    {
        await using var scope = services.CreateAsyncScope();

        return await CreateGrants(scope.ServiceProvider)
            .RotateRefreshTokenAsync(presentedToken, SessionClient.Unknown, TestToken);
    }

    private static SessionTokensService CreateGrants(
        IServiceProvider scoped,
        IRefreshTokenTable? table = null) =>
        new(CreateIssuer(scoped, table), CreateRotation(scoped, table));

    private static RefreshTokenIssuer CreateIssuer(
        IServiceProvider scoped,
        IRefreshTokenTable? table = null,
        TimeProvider? clock = null,
        RefreshTokenOptions? options = null) =>
        new(
            table ?? scoped.GetRequiredService<IRefreshTokenTable>(),
            scoped.GetRequiredService<IRefreshTokenFamilyTable>(),
            Substitute.For<IFirstAccessTokenIssuer>(),
            new SignInLanguageService(Substitute.For<IAppUserDirectory>(), new FixedLanguage("en")),
            scoped.GetRequiredService<IContextUnitOfWork<AuthDbContext>>(),
            clock ?? scoped.GetRequiredService<TimeProvider>(),
            new OptionsWrapper<RefreshTokenOptions>(options ?? new RefreshTokenOptions()));

    private static RefreshTokenRotationService CreateRotation(
        IServiceProvider scoped,
        IRefreshTokenTable? table = null,
        TimeProvider? clock = null,
        RefreshTokenOptions? options = null) =>
        new(
            table ?? scoped.GetRequiredService<IRefreshTokenTable>(),
            scoped.GetRequiredService<IRefreshTokenFamilyTable>(),
            scoped.GetRequiredService<IContextUnitOfWork<AuthDbContext>>(),
            scoped.GetRequiredService<AuthDbContext>(),
            clock ?? scoped.GetRequiredService<TimeProvider>(),
            new OptionsWrapper<RefreshTokenOptions>(options ?? new RefreshTokenOptions()));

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
