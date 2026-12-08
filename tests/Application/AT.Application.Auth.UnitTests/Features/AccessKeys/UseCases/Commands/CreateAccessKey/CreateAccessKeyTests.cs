using AppTemplate.Application.Auth.Features.AccessKeys.Configuration.Options;
using AppTemplate.Application.Auth.Features.AccessKeys.Model.Policies;
using AppTemplate.Application.Auth.Features.AccessKeys.Ports.AccessKeys;
using AppTemplate.Application.Auth.Features.AccessKeys.UseCases.Commands.CreateAccessKey;
using AppTemplate.Application.Auth.Features.SecurityEvents.Ports.SecurityEventLog;
using AppTemplate.Application.Auth.UnitTests.TestDoubles;
using AppTemplate.Application.Core.Common.Results;
using Microsoft.Extensions.Options;
using NSubstitute;
using Shouldly;
using Xunit;

namespace AppTemplate.Application.Auth.UnitTests.Features.AccessKeys.UseCases.Commands.CreateAccessKey;

public sealed class CreateAccessKeyTests
{
    private const string _password = TheReAuthenticationPolicy.Password;

    private static readonly string[] _bothScopes = ["read", "write"];

    private static readonly Guid _callerId = Guid.CreateVersion7();
    private static readonly DateTimeOffset _now = TheClock.DefaultInstant;
    private static readonly AccessKeysOptions _options = new() { MaximumLifetimeInDays = 30 };

    private readonly IAccessKeysService _accessKeys = Substitute.For<IAccessKeysService>();
    private readonly ISecurityEventLog _securityEventLog = Substitute.For<ISecurityEventLog>();

    private static CancellationToken TestToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AnAnonymousCaller_IsRefused()
    {
        var result = await UseCaseFor(StubCurrentUser.Anonymous).Handle(ARequest(), TestToken);

        result.IsFailure.ShouldBeTrue();
        result.Error!.Code.ShouldBe("auth.required");
        _accessKeys.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task AnInvalidRequest_NeverReachesThePort()
    {
        var result = await UseCase().Handle(new CreateAccessKeyCommand("CI", ["admin"], null, _password, null), TestToken);

        result.IsFailure.ShouldBeTrue();
        result.Error!.Type.ShouldBe(ErrorType.Validation);
        _accessKeys.ReceivedCalls().ShouldBeEmpty();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task AnExpiryNotInTheFuture_IsRefusedNamingTheField(int secondsFromNow)
    {
        var result = await UseCase().Handle(
            new CreateAccessKeyCommand("CI", ["read"], _now.AddSeconds(secondsFromNow), _password, null), TestToken);

        result.IsFailure.ShouldBeTrue();
        result.Error!.Details!.Keys.ShouldBe(["expiresAt"]);
        _accessKeys.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task AnExpiryBeyondTheMaximumLifetime_IsRefusedNamingTheField()
    {
        var result = await UseCase().Handle(
            new CreateAccessKeyCommand("CI", ["read"], _now + _options.MaximumLifetime + TimeSpan.FromSeconds(1), _password, null),
            TestToken);

        result.IsFailure.ShouldBeTrue();
        result.Error!.Details!["expiresAt"].ShouldBe(["The expiry must be within 30 days."]);
        _accessKeys.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task AKeyAskedWithoutAnExpiry_ExpiresAtTheMaximumLifetime()
    {
        GivenTheAccountHolds(0);
        GivenTheKeyIsIssued();

        var result = await UseCase().Handle(ARequest(), TestToken);

        result.Value.ExpiresAt.ShouldBe(_now + _options.MaximumLifetime);
        await _accessKeys.Received(1).IssueAsync(
            _callerId,
            Arg.Any<string>(),
            Arg.Any<IReadOnlyList<string>>(),
            _now + _options.MaximumLifetime,
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ARefusedProof_IssuesNothing()
    {
        var result = await UseCase().Handle(new CreateAccessKeyCommand("CI", ["read"], null, "not it", null), TestToken);

        result.Error!.Details!.Keys.ShouldBe(["currentPassword"]);
        _accessKeys.ReceivedCalls().ShouldBeEmpty();
        _securityEventLog.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task AnAccountAtTheLimit_IsRefused_AndNothingIsIssued()
    {
        GivenTheAccountHolds(AccessKeyPolicy.MaxActiveKeysPerAccount);

        var result = await UseCase().Handle(ARequest(), TestToken);

        result.IsFailure.ShouldBeTrue();
        result.Error!.Code.ShouldBe("auth.accessKey.limitReached");
        result.Error.Type.ShouldBe(ErrorType.Conflict);
        await _accessKeys.DidNotReceiveWithAnyArgs().IssueAsync(
            Guid.Empty, "", [], default, Arg.Any<CancellationToken>());
        _securityEventLog.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task AnAccountOneBelowTheLimit_GetsItsKey()
    {
        GivenTheAccountHolds(AccessKeyPolicy.MaxActiveKeysPerAccount - 1);
        GivenTheKeyIsIssued();

        var result = await UseCase().Handle(ARequest(), TestToken);

        result.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task AProvedCaller_GetsTheKeyOnce_WithWhatItAskedFor_AndTheFactIsRecorded()
    {
        GivenTheAccountHolds(0);
        var issued = GivenTheKeyIsIssued();
        var expiresAt = _now + _options.MaximumLifetime;

        var result = await UseCase().Handle(
            new CreateAccessKeyCommand("CI", _bothScopes, expiresAt, _password, null), TestToken);

        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldBe(new CreateAccessKeyOutcome(
            issued.Id, "CI", issued.Prefix, result.Value.Scopes, issued.CreatedAt, expiresAt, issued.Key));
        result.Value.Scopes.ShouldBe(_bothScopes);
        await _accessKeys.Received(1).IssueAsync(
            _callerId,
            "CI",
            Arg.Is<IReadOnlyList<string>>(scopes => scopes.SequenceEqual(_bothScopes)),
            expiresAt,
            Arg.Any<CancellationToken>());
        await _securityEventLog.Received(1).RecordAsync(
            Arg.Is<SecurityEvent>(e => e.Kind == SecurityEventKind.AccessKeyCreated && e.UserId == _callerId));
    }

    private static CreateAccessKeyCommand ARequest() => new("CI", ["read"], null, _password, null);

    private void GivenTheAccountHolds(int liveKeys) =>
        _accessKeys.CountLiveAsync(_callerId, Arg.Any<CancellationToken>()).Returns(liveKeys);

    private IssuedAccessKey GivenTheKeyIsIssued()
    {
        var issued = new IssuedAccessKey(Guid.CreateVersion7(), "ak_the-secret", "ak_the-secr", _now);

        _accessKeys.IssueAsync(
                _callerId,
                Arg.Any<string>(),
                Arg.Any<IReadOnlyList<string>>(),
                Arg.Any<DateTimeOffset>(),
                Arg.Any<CancellationToken>())
            .Returns(issued);

        return issued;
    }

    private ValidatedHandler<CreateAccessKeyCommand, Result<CreateAccessKeyOutcome>> UseCase() => UseCaseFor(StubCurrentUser.WithId(_callerId));

    private ValidatedHandler<CreateAccessKeyCommand, Result<CreateAccessKeyOutcome>> UseCaseFor(StubCurrentUser caller) =>
        new(new CreateAccessKeyCommandHandler(_accessKeys,
            TheReAuthenticationPolicy.OverAPasswordAccount(_callerId),
            TheClock.Start(),
            Options.Create(_options),
            _securityEventLog,
            caller).Handle, new CreateAccessKeyCommandValidator());
}
