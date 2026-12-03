using AppTemplate.Application.Core.Common.Concurrency;
using AppTemplate.Application.Core.Common.Results;
using AppTemplate.Domain.Core.Common.Exceptions;
using Microsoft.AspNetCore.Http;

namespace AppTemplate.Presentation.Core.Http.Errors;

public static class ExceptionProblems
{
    public static ExceptionProblem For(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);

        return exception switch
        {
            ConcurrencyConflictException => new(
                StatusCodes.Status409Conflict,
                "Conflict",
                "concurrency.conflict",
                "The resource was changed by another request. Reload it and apply the change again."),

            UniquenessConflictException => new(
                StatusCodes.Status409Conflict,
                "Conflict",
                "uniqueness.conflict",
                "A resource with the same unique value already exists."),

            DomainException => InvariantViolation(),

            _ => new(
                StatusCodes.Status500InternalServerError,
                "Unexpected error",
                "server.unexpected",
                "An unexpected error occurred. Contact support with the trace identifier if it persists."),
        };
    }

    private static ExceptionProblem InvariantViolation()
    {
        var error = CommonErrors.InvariantViolated(
            "The request could not be completed because it violates a business rule.");

        return new(
            ErrorStatuses.StatusCodeFor(error.Type),
            ErrorStatuses.TitleFor(error.Type),
            error.Code,
            error.Message);
    }
}
