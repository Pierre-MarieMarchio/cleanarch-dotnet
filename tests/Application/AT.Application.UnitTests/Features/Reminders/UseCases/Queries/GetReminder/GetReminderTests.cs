using AppTemplate.Application.Core.Common.Concurrency;
using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Application.Core.Common.Results;
using AppTemplate.Application.Features.Reminders.Model.Dtos;
using AppTemplate.Application.Features.Reminders.Model.Mapping;
using AppTemplate.Application.Features.Reminders.Ports.ReminderQueries;
using AppTemplate.Application.Features.Reminders.UseCases.Queries.GetReminder;
using AppTemplate.Application.UnitTests.TestDoubles;
using AppTemplate.Domain.Core.Common.Primitives;
using NSubstitute;
using Shouldly;
using Xunit;

namespace AppTemplate.Application.UnitTests.Features.Reminders.UseCases.Queries.GetReminder;

public sealed class GetReminderTests
{
    private static readonly UserId _callerId = UserId.Create(Guid.CreateVersion7());

    private readonly IReminderQueries _queries = Substitute.For<IReminderQueries>();

    private static CancellationToken TestToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AnAnonymousCaller_IsRefusedAndReadsNothing()
    {
        var result = await UseCaseFor(StubCurrentUser.Anonymous)
            .Handle(new GetReminderQuery(Guid.CreateVersion7()), TestToken);

        result.Error!.Type.ShouldBe(ErrorType.Unauthorized);
        await _queries.DidNotReceive().GetAsync(Arg.Any<UserId>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AnEmptyReminderId_IsRejected()
    {
        var result = await UseCase().Handle(new GetReminderQuery(Guid.Empty), TestToken);

        result.Error!.Type.ShouldBe(ErrorType.Validation);
    }

    [Fact]
    public async Task AReminderTheCallerDoesNotOwn_IsReportedAsNotFound()
    {
        var reminderId = Guid.CreateVersion7();
        _queries.GetAsync(_callerId, reminderId, Arg.Any<CancellationToken>()).Returns((Versioned<ReminderDto>?)null);

        var result = await UseCase().Handle(new GetReminderQuery(reminderId), TestToken);

        result.Error!.Type.ShouldBe(ErrorType.NotFound);
        result.Error.Code.ShouldBe("reminder.notFound");
    }

    [Fact]
    public async Task TheCallersReminder_ComesBackWithItsVersion()
    {
        var stored = new Versioned<ReminderDto>(ReminderDtoMapping.ToDto(AReminder.OwnedBy(_callerId)), 7);
        _queries.GetAsync(_callerId, stored.Value.Id, Arg.Any<CancellationToken>()).Returns(stored);

        var result = await UseCase().Handle(new GetReminderQuery(stored.Value.Id), TestToken);

        result.Value.ShouldBe(stored);
    }

    private ValidatedHandler<GetReminderQuery, Result<Versioned<ReminderDto>>> UseCaseFor(ICurrentUser currentUser) =>
        new(new GetReminderQueryHandler(_queries, currentUser).Handle, new GetReminderQueryValidator());

    private ValidatedHandler<GetReminderQuery, Result<Versioned<ReminderDto>>> UseCase() => UseCaseFor(StubCurrentUser.WithId(_callerId));
}
