using AppTemplate.Application.Auth.Common.Policies;
using AppTemplate.Application.Auth.Features.Accounts.Ports.SecurityStamps;
using AppTemplate.Application.Auth.Features.SecurityEvents.Ports.SecurityEventLog;
using AppTemplate.Application.Auth.Features.Sessions.Ports.SessionTokens;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Shouldly;
using Xunit;

namespace AppTemplate.Application.Auth.UnitTests.Common.Policies;

public sealed class CredentialInvalidationPolicyTests
{
    private static readonly Guid _userId = Guid.CreateVersion7();

    private readonly ISecurityStampService _securityStamps = Substitute.For<ISecurityStampService>();
    private readonly ISessionTokensService _sessionTokens = Substitute.For<ISessionTokensService>();
    private readonly ISecurityEventLog _securityEventLog = Substitute.For<ISecurityEventLog>();

    private CredentialInvalidationPolicy Policy => new(_securityStamps, _sessionTokens, _securityEventLog);

    private static CancellationToken TestToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task EveryInvalidation_RevokesTheGrantsThenRotatesTheStampThenRecordsIt()
    {
        _securityStamps.RotateAsync(_userId, Arg.Any<CancellationToken>()).Returns(true);
        var currentSessionId = Guid.CreateVersion7();

        await Policy.InvalidateAsync(_userId, TestToken);
        await Policy.InvalidateOtherSessionsAsync(_userId, currentSessionId, TestToken);

        Received.InOrder(() =>
        {
            _sessionTokens.RevokeAllRefreshTokensAsync(_userId, null, Arg.Any<CancellationToken>());
            _securityStamps.RotateAsync(_userId, Arg.Any<CancellationToken>());
            _securityEventLog.RecordAsync(SecurityEvent.SecurityStampRotated(_userId));
            _sessionTokens.RevokeAllRefreshTokensAsync(_userId, currentSessionId, Arg.Any<CancellationToken>());
            _securityStamps.RotateAsync(_userId, Arg.Any<CancellationToken>());
            _securityEventLog.RecordAsync(SecurityEvent.SecurityStampRotated(_userId));
        });
    }

    [Fact]
    public async Task AStampThatCannotTurn_LeavesTheGrantsRevokedAndRecordsNothing()
    {
        _securityStamps.RotateAsync(_userId, Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("lost the race twice"));

        await Should.ThrowAsync<InvalidOperationException>(() => Policy.InvalidateAsync(_userId, TestToken));

        await _sessionTokens.Received(1).RevokeAllRefreshTokensAsync(_userId, null, Arg.Any<CancellationToken>());
        _securityEventLog.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task AnAccountWhoseStampDidNotTurn_IsNotRecordedAsRotated()
    {
        _securityStamps.RotateAsync(_userId, Arg.Any<CancellationToken>()).Returns(false);

        await Policy.InvalidateAsync(_userId, TestToken);

        _securityEventLog.ReceivedCalls().ShouldBeEmpty();
    }
}
