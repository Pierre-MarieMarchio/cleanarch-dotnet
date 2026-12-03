using AppTemplate.Application.Features.Reminders.Configuration.Options;
using AppTemplate.Application.Features.Reminders.Ports.SettledReminderStore;
using AppTemplate.Application.Features.Reminders.UseCases.Commands.PurgeSettledReminders;
using AppTemplate.Application.UnitTests.TestDoubles;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using Shouldly;
using Xunit;

namespace AppTemplate.Application.UnitTests.Features.Reminders.UseCases.Commands.PurgeSettledReminders;

public sealed class PurgeSettledRemindersTests
{
    private readonly ISettledReminderStore _store = Substitute.For<ISettledReminderStore>();
    private readonly FakeTimeProvider _clock = TheClock.Start();
    private readonly RemindersOptions _options = new() { RetentionInDays = 30, PurgeBatchSize = 2 };

    private static CancellationToken TestToken => TestContext.Current.CancellationToken;

    private PurgeSettledRemindersCommandHandler UseCase() => new(_store, Options.Create(_options), _clock);

    [Fact]
    public async Task ThePurge_CutsAtTheRetentionBeforeTheClock_InBatchesOfTheSetting()
    {
        await UseCase().Handle(new PurgeSettledRemindersCommand(), TestToken);

        await _store.Received(1).PurgeBatchAsync(TheClock.DefaultInstant.AddDays(-30), 2, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ThePurge_TakesBatchesUntilOneComesBackShort_AndCountsThemAll()
    {
        _store.PurgeBatchAsync(Arg.Any<DateTimeOffset>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(2, 2, 1, 2);

        var result = await UseCase().Handle(new PurgeSettledRemindersCommand(), TestToken);

        result.Value.ShouldBe(5);
        await _store.Received(3).PurgeBatchAsync(Arg.Any<DateTimeOffset>(), Arg.Any<int>(), Arg.Any<CancellationToken>());
    }
}
