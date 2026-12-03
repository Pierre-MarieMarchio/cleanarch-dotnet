using FluentValidation;

namespace AppTemplate.Application.Features.Reminders.UseCases.Queries.GetReminder;

public sealed class GetReminderQueryValidator : AbstractValidator<GetReminderQuery>
{
    public GetReminderQueryValidator()
    {
        RuleFor(query => query.ReminderId)
            .NotEmpty().WithMessage("A reminder id is required.");
    }
}
