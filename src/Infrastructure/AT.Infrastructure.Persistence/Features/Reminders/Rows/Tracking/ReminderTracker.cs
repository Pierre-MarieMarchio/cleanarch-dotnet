using AppTemplate.Domain.Features.Reminders.Model.Entities;
using AppTemplate.Infrastructure.Core.Common.Saving.Tracking;
using AppTemplate.Infrastructure.Persistence.Features.Reminders.Rows.Mapping;
using AppTemplate.Infrastructure.Persistence.Features.Reminders.Rows.Models;

namespace AppTemplate.Infrastructure.Persistence.Features.Reminders.Rows.Tracking;

internal sealed class ReminderTracker(IReminderMapper mapper)
    : AggregateTracker<Reminder, ReminderRecord>(record => record.Version, mapper.WriteTo);
