using AppTemplate.Application.Core.Common.Results;
using AppTemplate.Presentation.Core.Http.Errors;
using Microsoft.AspNetCore.Mvc;

namespace AppTemplate.Api.Common.Errors;

public static class ErrorMapping
{
    public static ActionResult ToActionResult(this Error error, HttpContext httpContext)
    {
        ArgumentNullException.ThrowIfNull(error);
        ArgumentNullException.ThrowIfNull(httpContext);

        int status = ErrorStatuses.StatusCodeFor(error.Type);

        ProblemDetails problem = error.Details is { Count: > 0 } details
            ? new ValidationProblemDetails(ToFieldErrors(details))
            {
                Status = status,
                Title = ErrorStatuses.TitleFor(error.Type),
                Detail = error.Message,
            }
            : new ProblemDetails
            {
                Status = status,
                Title = ErrorStatuses.TitleFor(error.Type),
                Detail = error.Message,
            };

        problem.Extensions["code"] = error.Code;

        ProblemDetailsNormaliser.Normalise(problem, httpContext);

        ObjectResult result = error.MaxAuthenticationAge is { } maxAge
            ? new InsufficientUserAuthenticationResult(problem, maxAge)
            : new ObjectResult(problem);

        result.StatusCode = status;
        result.ContentTypes.Add("application/problem+json");

        return result;
    }

    private static Dictionary<string, string[]> ToFieldErrors(
        IReadOnlyDictionary<string, IReadOnlyList<string>> details) =>
        details.ToDictionary(pair => pair.Key, pair => pair.Value.ToArray(), StringComparer.Ordinal);
}
