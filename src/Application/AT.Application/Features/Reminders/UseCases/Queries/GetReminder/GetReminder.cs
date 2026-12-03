using AppTemplate.Application.Core.Common.Concurrency;
using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Application.Core.Common.Results;
using AppTemplate.Application.Features.Reminders.Model.Dtos;
using AppTemplate.Application.Features.Reminders.Model.Errors;
using AppTemplate.Application.Features.Reminders.Ports.ReminderQueries;
using Mediator;

namespace AppTemplate.Application.Features.Reminders.UseCases.Queries.GetReminder;

public sealed record GetReminderQuery(Guid ReminderId) : IQuery<Result<Versioned<ReminderDto>>>;

public sealed class GetReminderQueryHandler(
    IReminderQueries queries,
    ICurrentUser currentUser) : IQueryHandler<GetReminderQuery, Result<Versioned<ReminderDto>>>
{
    public async ValueTask<Result<Versioned<ReminderDto>>> Handle(
        GetReminderQuery query,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        var userId = currentUser.RequireUserId();

        if (userId.IsFailure)
        {
            return userId.To<Versioned<ReminderDto>>();
        }

        var reminder = await queries.GetAsync(userId.Value, query.ReminderId, cancellationToken);

        return reminder is null
            ? Result.Failure<Versioned<ReminderDto>>(ReminderErrors.ReminderNotFound(query.ReminderId))
            : reminder;
    }
}
