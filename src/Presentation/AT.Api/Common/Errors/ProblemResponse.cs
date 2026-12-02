using Microsoft.AspNetCore.Mvc;

namespace AppTemplate.Api.Common.Errors;

internal static class ProblemResponse
{
    internal const string ContentType = "application/problem+json";

    internal static Task WriteAsync(
        HttpContext context,
        int status,
        string code,
        string title,
        string detail,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        var problem = new ProblemDetails
        {
            Status = status,
            Title = title,
            Detail = detail,
        };

        problem.Extensions["code"] = code;
        ProblemDetailsNormaliser.Normalise(problem, context);

        context.Response.StatusCode = status;

        return context.Response.WriteAsJsonAsync(problem, options: null, ContentType, cancellationToken);
    }
}
