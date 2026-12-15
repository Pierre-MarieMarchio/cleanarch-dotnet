using AppTemplate.Application.Auth.Features.Accounts.Ports.PendingRegistrations;
using AppTemplate.Application.Auth.Features.Accounts.UseCases.Commands.PurgeExpiredPendingRegistrations;
using AppTemplate.Application.Auth.UnitTests.TestDoubles;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using Shouldly;
using Xunit;

namespace AppTemplate.Application.Auth.UnitTests.Features.Accounts.UseCases.Commands.PurgeExpiredPendingRegistrations;

public sealed class PurgeExpiredPendingRegistrationsTests
{
    private readonly IPendingRegistrations _pendingRegistrations = Substitute.For<IPendingRegistrations>();
    private readonly FakeTimeProvider _clock = TheClock.Start();

    private static CancellationToken TestToken => TestContext.Current.CancellationToken;

    private PurgeExpiredPendingRegistrationsCommandHandler UseCase() => new(_pendingRegistrations, _clock);

    [Fact]
    public async Task ExecuteAsync_PassesTheClocksInstant_ToThePort()
    {
        await UseCase().Handle(new PurgeExpiredPendingRegistrationsCommand(), TestToken);

        await _pendingRegistrations.Received(1)
            .PurgeExpiredAsync(TheClock.DefaultInstant, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ExecuteAsync_Returns_ThePortsCount()
    {
        _pendingRegistrations.PurgeExpiredAsync(Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns(4);

        var result = await UseCase().Handle(new PurgeExpiredPendingRegistrationsCommand(), TestToken);

        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldBe(4);
    }
}
