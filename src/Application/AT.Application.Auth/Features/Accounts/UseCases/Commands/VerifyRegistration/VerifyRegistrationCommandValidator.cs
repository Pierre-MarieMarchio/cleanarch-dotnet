using FluentValidation;

namespace AppTemplate.Application.Auth.Features.Accounts.UseCases.Commands.VerifyRegistration;

public sealed class VerifyRegistrationCommandValidator : AbstractValidator<VerifyRegistrationCommand>
{
    public const int MaximumRegistrationIdLength = 128;

    public const int MaximumCodeLength = 32;

    public VerifyRegistrationCommandValidator()
    {
        RuleFor(x => x.RegistrationId)
            .NotEmpty().WithMessage("Registration id is required.")
            .MaximumLength(MaximumRegistrationIdLength)
            .WithMessage($"Registration id must not exceed {MaximumRegistrationIdLength} characters.");

        RuleFor(x => x.Code)
            .NotEmpty().WithMessage("Code is required.")
            .MaximumLength(MaximumCodeLength).WithMessage($"Code must not exceed {MaximumCodeLength} characters.");
    }
}
