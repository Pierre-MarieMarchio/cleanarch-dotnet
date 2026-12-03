using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.Extensions.Logging;

namespace AppTemplate.Presentation.Core.Http.Errors;

internal sealed class GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    private const string _clientClosedCode = "request.cancelled";

    private static readonly ExceptionProblem _serverTimeout = new(
        StatusCodes.Status504GatewayTimeout,
        "Request timeout",
        "request.timeout",
        "The server did not complete the request within its configured timeout.");

    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        if (exception is OperationCanceledException && httpContext.Features.Get<IHttpRequestTimeoutFeature>() is null)
        {
            ClientClosed(httpContext);

            return true;
        }

        var problem = exception is OperationCanceledException ? _serverTimeout : ExceptionProblems.For(exception);

        Log(httpContext, exception, problem.Status);

        await ProblemResponse.WriteAsync(httpContext, problem.Status, problem.Code, problem.Title, problem.Detail, cancellationToken);

        return true;
    }

    private void ClientClosed(HttpContext httpContext)
    {
        if (!httpContext.Response.HasStarted)
        {
            httpContext.Response.StatusCode = StatusCodes.Status499ClientClosedRequest;
        }

        if (logger.IsEnabled(LogLevel.Information))
        {
            logger.LogInformation(
                "Request {Path} was cancelled by the client: {Code}.",
                WithoutLineBreaks(httpContext.Request.Path.ToString()),
                _clientClosedCode);
        }
    }

    private void Log(HttpContext httpContext, Exception exception, int status)
    {
        if (status == StatusCodes.Status409Conflict)
        {
            if (logger.IsEnabled(LogLevel.Warning))
            {
                logger.LogWarning(
                    exception,
                    "Conflict while handling {Method} {Path}.",
                    WithoutLineBreaks(httpContext.Request.Method),
                    WithoutLineBreaks(httpContext.Request.Path.ToString()));
            }
        }
        else if (status == StatusCodes.Status504GatewayTimeout)
        {
            if (logger.IsEnabled(LogLevel.Warning))
            {
                logger.LogWarning(
                    exception,
                    "Request {Method} {Path} exceeded its request timeout.",
                    WithoutLineBreaks(httpContext.Request.Method),
                    WithoutLineBreaks(httpContext.Request.Path.ToString()));
            }
        }
        else
        {
            logger.LogError(
                exception,
                "Unhandled {ExceptionType} while handling {Method} {Path}.",
                exception.GetType().Name,
                WithoutLineBreaks(httpContext.Request.Method),
                WithoutLineBreaks(httpContext.Request.Path.ToString()));
        }
    }

    private static string WithoutLineBreaks(string value) =>
        value.Replace("\r", string.Empty, StringComparison.Ordinal).Replace("\n", string.Empty, StringComparison.Ordinal);
}
