using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace AppTemplate.Presentation.Core.Http.Errors;

public static class ProblemResponse
{
    public const string ContentType = "application/problem+json";

    public static Task WriteAsync(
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
