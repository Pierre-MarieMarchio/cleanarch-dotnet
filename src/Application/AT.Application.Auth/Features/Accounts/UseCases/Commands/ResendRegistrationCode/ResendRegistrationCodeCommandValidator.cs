using FluentValidation;

namespace AppTemplate.Application.Auth.Features.Accounts.UseCases.Commands.ResendRegistrationCode;

public sealed class ResendRegistrationCodeCommandValidator : AbstractValidator<ResendRegistrationCodeCommand>
{
    public const int MaximumRegistrationIdLength = 128;

    public ResendRegistrationCodeCommandValidator() =>
        RuleFor(x => x.RegistrationId)
            .NotEmpty().WithMessage("Registration id is required.")
            .MaximumLength(MaximumRegistrationIdLength)
            .WithMessage($"Registration id must not exceed {MaximumRegistrationIdLength} characters.");
}
