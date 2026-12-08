using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace AppTemplate.Presentation.Core.Http.Errors;

public static class ProblemDetailsNormaliser
{
    public const string FallbackCode = "request.failed";

    public static void Normalise(ProblemDetails problem, HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(problem);
        ArgumentNullException.ThrowIfNull(context);

        if (!problem.Extensions.TryGetValue("code", out object? codeValue))
        {
            int status = problem.Status ?? context.Response.StatusCode;
            codeValue = CodeFor(status);
            problem.Extensions["code"] = codeValue;
        }

        problem.Extensions["traceId"] = context.TraceIdentifier;

        if (string.IsNullOrEmpty(problem.Type))
        {
            string baseUri = context.RequestServices
                .GetRequiredService<IOptions<ProblemTypesOptions>>()
                .Value.BaseUri;

            problem.Type = ProblemTypes.For((string)codeValue!, baseUri);
        }
    }

    public static string CodeFor(int status) => status switch
    {
        StatusCodes.Status400BadRequest => "request.malformed",
        StatusCodes.Status401Unauthorized => "auth.required",
        StatusCodes.Status403Forbidden => "auth.forbidden",
        StatusCodes.Status404NotFound => "route.notFound",
        StatusCodes.Status405MethodNotAllowed => "request.methodNotAllowed",
        StatusCodes.Status406NotAcceptable => "request.notAcceptable",
        StatusCodes.Status413PayloadTooLarge => "request.tooLarge",
        StatusCodes.Status415UnsupportedMediaType => "request.unsupportedMediaType",
        StatusCodes.Status500InternalServerError => "server.unexpected",
        _ => FallbackCode,
    };
}
