//#if (accessKeys)
using AppTemplate.Application.Auth.Features.AccessKeys.Ports.AccessKeys;
//#endif
using AppTemplate.Application.Auth.Features.Accounts.Ports.EmailTokens;
using AppTemplate.Application.Auth.Features.Accounts.Ports.SecurityStamps;
using AppTemplate.Application.Auth.Features.Accounts.UseCases.Commands.ResetPassword;
using AppTemplate.Application.Auth.Features.SecurityEvents.Ports.SecurityEventLog;
using AppTemplate.Application.Auth.Features.Sessions.Ports.SessionTokens;
using AppTemplate.Application.Auth.UnitTests.TestDoubles;
using AppTemplate.Application.Core.Common.Results;
using NSubstitute;
using Shouldly;
using Xunit;

namespace AppTemplate.Application.Auth.UnitTests.Features.Accounts.UseCases.Commands.ResetPassword;

public sealed class ResetPasswordTests
{
    private readonly IEmailTokensService _emailTokens = Substitute.For<IEmailTokensService>();
    private readonly ISessionTokensService _sessionTokens = Substitute.For<ISessionTokensService>();
    private readonly ISecurityEventLog _securityEventLog = Substitute.For<ISecurityEventLog>();
    private readonly ISecurityStampService _securityStamps = Substitute.For<ISecurityStampService>();
    //#if (accessKeys)
    private readonly IAccessKeysService _accessKeys = Substitute.For<IAccessKeysService>();
    //#endif
    private readonly ValidatedHandler<ResetPasswordCommand, Result> _useCase;

    public ResetPasswordTests()
    {
        _securityStamps.RotateAsync(Guid.Empty, TestToken).ReturnsForAnyArgs(true);
        _useCase = new(
            new ResetPasswordCommandHandler(
                _emailTokens,
                //#if (accessKeys)
                _accessKeys,
                //#endif
                TheCredentialInvalidationPolicy.Over(_sessionTokens, _securityEventLog, _securityStamps)).Handle,
            new ResetPasswordCommandValidator());
    }

    private static CancellationToken TestToken => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("", "a-token", "correct horse battery")]
    [InlineData("someone@example.com", "", "correct horse battery")]
    [InlineData("someone@example.com", "a-token", "")]
    public async Task AMalformedRequest_NeverRedeemsAnything(string email, string token, string newPassword)
    {
        var result = await _useCase.Handle(new ResetPasswordCommand(email, token, newPassword), TestToken);

        result.IsFailure.ShouldBeTrue();
        result.Error!.Type.ShouldBe(ErrorType.Validation);
        _emailTokens.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task ASuccessfulReset_Succeeds()
    {
        var userId = Guid.CreateVersion7();
        GivenTheOutcomeIs(PasswordResetOutcome.Succeeded(userId));

        var result = await _useCase.Handle(ARequest(), TestToken);

        result.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task AnUnknownAddressOrABadToken_AnswerWithTheSameError()
    {
        GivenTheOutcomeIs(PasswordResetOutcome.InvalidToken);

        var result = await _useCase.Handle(ARequest(), TestToken);

        result.IsFailure.ShouldBeTrue();
        result.Error.ShouldBe(Error.Validation(
            "auth.resetPassword.invalid",
            "The password reset link is invalid or has expired."));
    }

    [Fact]
    public async Task ARejectedNewPassword_ReportsTheStoresMessageOnTheNewPasswordField()
    {
        GivenTheOutcomeIs(PasswordResetOutcome.Rejected("Passwords must have at least one digit."));

        var result = await _useCase.Handle(ARequest(), TestToken);

        result.IsFailure.ShouldBeTrue();
        result.Error!.Details!["newPassword"].ShouldContain("Passwords must have at least one digit.");
        result.Error.Details.ContainsKey("password").ShouldBeFalse();
    }

    [Fact]
    public async Task ASuccessfulReset_RevokesEveryRefreshTokenForTheAccount()
    {
        var userId = Guid.CreateVersion7();
        GivenTheOutcomeIs(PasswordResetOutcome.Succeeded(userId));

        await _useCase.Handle(ARequest(), TestToken);

        await _sessionTokens.Received(1).RevokeAllRefreshTokensAsync(userId, cancellationToken: Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ASuccessfulReset_RecordsTheSecurityStampRotation()
    {
        var userId = Guid.CreateVersion7();
        GivenTheOutcomeIs(PasswordResetOutcome.Succeeded(userId));

        await _useCase.Handle(ARequest(), TestToken);

        await _securityEventLog.Received(1).RecordAsync(SecurityEvent.SecurityStampRotated(userId));
    }

    [Fact]
    public async Task AFailedReset_RevokesNothing()
    {
        GivenTheOutcomeIs(PasswordResetOutcome.InvalidToken);

        await _useCase.Handle(ARequest(), TestToken);

        await _sessionTokens.DidNotReceiveWithAnyArgs().RevokeAllRefreshTokensAsync(Guid.Empty, cancellationToken: Arg.Any<CancellationToken>());
        _securityEventLog.ReceivedCalls().ShouldBeEmpty();
    }

    //#if (accessKeys)
    [Fact]
    public async Task AStampThatCannotTurn_StillLeavesTheAccessKeysRevoked()
    {
        var userId = Guid.CreateVersion7();
        GivenTheOutcomeIs(PasswordResetOutcome.Succeeded(userId));
        _securityStamps.RotateAsync(userId, Arg.Any<CancellationToken>())
            .Returns(Task.FromException<bool>(new InvalidOperationException("lost the race twice")));

        await Should.ThrowAsync<InvalidOperationException>(() => _useCase.Handle(ARequest(), TestToken).AsTask());

        await _accessKeys.Received(1).RevokeAllAsync(userId, Arg.Any<CancellationToken>());
    }

    //#endif
    private static ResetPasswordCommand ARequest() => new("someone@example.com", "a-token", "correct horse battery");

    private void GivenTheOutcomeIs(PasswordResetOutcome reset) =>
        _emailTokens.ResetPasswordAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(reset);
}
