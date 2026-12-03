using AppTemplate.Application.Auth.Common.Policies;
using AppTemplate.Application.Auth.Features.Accounts.Ports.Accounts;
using AppTemplate.Application.Auth.Features.Accounts.Ports.ReAuthentication;
using AppTemplate.Application.Auth.Features.SecurityEvents.Ports.SecurityEventLog;
using AppTemplate.Application.Auth.Features.Sessions.Ports.CurrentSession;
using AppTemplate.Application.Auth.Features.TwoFactor.Ports.TwoFactor;
using AppTemplate.Application.Auth.UnitTests.TestDoubles;
using AppTemplate.Application.Core.Common.Results;
using NSubstitute;
using Shouldly;
using Xunit;

namespace AppTemplate.Application.Auth.UnitTests.Common.Policies;

public sealed class ReAuthenticationPolicyTests
{
    private const string _password = "the password";
    private const string _code = "123456";

    private static readonly TimeSpan _window = ReAuthenticationPolicy.RecentSignInWindow;
    private static readonly Guid _userId = Guid.CreateVersion7();
    private static readonly DateTimeOffset _now = TheClock.DefaultInstant;

    private readonly IAccountsService _accounts = Substitute.For<IAccountsService>();
    private readonly IReAuthenticationService _reAuthentication = Substitute.For<IReAuthenticationService>();
    private readonly ITwoFactorService _twoFactor = Substitute.For<ITwoFactorService>();
    private readonly ICurrentSession _currentSession = Substitute.For<ICurrentSession>();
    private readonly ISecurityEventLog _securityEventLog = Substitute.For<ISecurityEventLog>();

    private static CancellationToken TestToken => TestContext.Current.CancellationToken;

    [Fact]
    public void TheWindow_IsFiveMinutes() => _window.ShouldBe(TimeSpan.FromMinutes(5));

    [Fact]
    public async Task AnAccountThatNoLongerExists_IsRefusedAsUnauthenticated()
    {
        _accounts.FindProfileAsync(_userId, Arg.Any<CancellationToken>()).Returns((UserProfile?)null);

        var result = await Policy().VerifyAsync(_userId, _password, _code, TestToken);

        result.Error.ShouldBe(CommonErrors.NotAuthenticated);
        _reAuthentication.ReceivedCalls().ShouldBeEmpty();
        _twoFactor.ReceivedCalls().ShouldBeEmpty();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not it")]
    public async Task APasswordAccount_WithoutItsPassword_IsRefusedNamingTheField(string? password)
    {
        GivenTheProfile(hasPassword: true, twoFactorEnabled: false);

        var result = await Policy().VerifyAsync(_userId, password, null, TestToken);

        result.Error!.Details!.Keys.ShouldBe(["currentPassword"]);
    }

    [Fact]
    public async Task APasswordAccount_IsReAuthenticatedByItsPasswordAlone_WhateverItsSignInTime()
    {
        GivenTheProfile(hasPassword: true, twoFactorEnabled: false);
        _currentSession.AuthenticatedAt.Returns((DateTimeOffset?)null);

        var result = await Policy().VerifyAsync(_userId, _password, null, TestToken);

        result.IsSuccess.ShouldBeTrue();
        await _twoFactor.DidNotReceive()
            .VerifyCodeAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("000000")]
    public async Task AnArmedAccount_WithItsPasswordButNotItsCode_IsRefusedNamingTheCode(string? code)
    {
        GivenTheProfile(hasPassword: true, twoFactorEnabled: true);

        var result = await Policy().VerifyAsync(_userId, _password, code, TestToken);

        result.Error!.Details!.Keys.ShouldBe(["twoFactorCode"]);
    }

    [Fact]
    public async Task AnArmedAccount_WithItsCodeButNotItsPassword_IsRefusedBeforeTheCodeIsSpent()
    {
        GivenTheProfile(hasPassword: true, twoFactorEnabled: true);

        var result = await Policy().VerifyAsync(_userId, "not it", _code, TestToken);

        result.Error!.Details!.Keys.ShouldBe(["currentPassword"]);
        await _twoFactor.DidNotReceive()
            .VerifyCodeAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AnArmedAccount_IsReAuthenticatedByItsPasswordAndItsCode()
    {
        GivenTheProfile(hasPassword: true, twoFactorEnabled: true);

        var result = await Policy().VerifyAsync(_userId, _password, _code, TestToken);

        result.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task AnArmedAccount_LockedOutByItsCodes_IsRefusedWithAnErrorOfItsOwn_AndTheLockoutIsRecorded()
    {
        GivenTheProfile(hasPassword: true, twoFactorEnabled: true);
        _twoFactor.VerifyCodeAsync(_userId, _code, Arg.Any<CancellationToken>())
            .Returns(ReAuthenticationStatus.LockedOut);

        var result = await Policy().VerifyAsync(_userId, _password, _code, TestToken);

        result.Error!.Code.ShouldBe("auth.account.lockedOut");
        await _securityEventLog.Received(1).RecordAsync(SecurityEvent.AccountLockedOut(_userId));
    }

    [Fact]
    public async Task APasswordAccount_LockedOutByItsPasswords_IsRefusedWithAnErrorOfItsOwn_AndTheLockoutIsRecorded()
    {
        GivenTheProfile(hasPassword: true, twoFactorEnabled: true);
        _reAuthentication.VerifyPasswordAsync(_userId, _password, Arg.Any<CancellationToken>())
            .Returns(ReAuthenticationStatus.LockedOut);

        var result = await Policy().VerifyAsync(_userId, _password, _code, TestToken);

        result.Error!.Code.ShouldBe("auth.account.lockedOut");
        await _securityEventLog.Received(1).RecordAsync(SecurityEvent.AccountLockedOut(_userId));
        await _twoFactor.DidNotReceive()
            .VerifyCodeAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AnAccountLockedBeforeTheAttempt_IsRefusedWithTheSameError_ButNoLockoutIsRecordedAgain()
    {
        GivenTheProfile(hasPassword: true, twoFactorEnabled: false);
        _reAuthentication.VerifyPasswordAsync(_userId, _password, Arg.Any<CancellationToken>())
            .Returns(ReAuthenticationStatus.AlreadyLockedOut);

        var result = await Policy().VerifyAsync(_userId, _password, null, TestToken);

        result.Error!.Code.ShouldBe("auth.account.lockedOut");
        await _securityEventLog.DidNotReceive().RecordAsync(Arg.Any<SecurityEvent>());
    }

    [Fact]
    public async Task APasswordlessAccount_SignedInWithinTheWindow_IsReAuthenticatedWithoutAProof()
    {
        GivenTheProfile(hasPassword: false, twoFactorEnabled: false);
        _currentSession.AuthenticatedAt.Returns(_now - _window);

        var result = await Policy().VerifyAsync(_userId, null, null, TestToken);

        result.IsSuccess.ShouldBeTrue();
        _reAuthentication.ReceivedCalls().ShouldBeEmpty();
        _twoFactor.ReceivedCalls().ShouldBeEmpty();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(null)]
    public async Task APasswordlessAccount_SignedInBeforeTheWindowOrAtNoKnownTime_IsAskedToSignInAgain(int? secondsPast)
    {
        GivenTheProfile(hasPassword: false, twoFactorEnabled: false);
        _currentSession.AuthenticatedAt.Returns(
            secondsPast is { } seconds ? _now - _window - TimeSpan.FromSeconds(seconds) : null);

        var result = await Policy().VerifyAsync(_userId, _password, _code, TestToken);

        result.Error!.Code.ShouldBe("auth.account.reAuthenticationRequired");
        _reAuthentication.ReceivedCalls().ShouldBeEmpty();
        _twoFactor.ReceivedCalls().ShouldBeEmpty();
    }

    private void GivenTheProfile(bool hasPassword, bool twoFactorEnabled)
    {
        _accounts.FindProfileAsync(_userId, Arg.Any<CancellationToken>())
            .Returns(new UserProfile(
                _userId,
                "someone@example.com",
                EmailConfirmed: true,
                [],
                _now,
                twoFactorEnabled,
                hasPassword));

        _reAuthentication.VerifyPasswordAsync(_userId, _password, Arg.Any<CancellationToken>())
            .Returns(ReAuthenticationStatus.Verified);
        _twoFactor.VerifyCodeAsync(_userId, _code, Arg.Any<CancellationToken>())
            .Returns(ReAuthenticationStatus.Verified);
    }

    private ReAuthenticationPolicy Policy() =>
        new(_accounts, _reAuthentication, _twoFactor, _securityEventLog, _currentSession, TheClock.Start());
}
