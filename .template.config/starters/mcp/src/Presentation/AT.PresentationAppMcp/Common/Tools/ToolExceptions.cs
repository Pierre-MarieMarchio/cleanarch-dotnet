using AppTemplate.Presentation.Core.Http.Errors;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace AppTemplate.PresentationAppMcp.Common.Tools;

internal static class ToolExceptions
{
    internal static IMcpServerBuilder AnswerToolExceptionsAsProblems(this IMcpServerBuilder server)
    {
        ArgumentNullException.ThrowIfNull(server);

        return server.WithRequestFilters(filters => filters.AddCallToolFilter(next => async (request, cancellationToken) =>
        {
            try
            {
                return await next(request, cancellationToken);
            }
            catch (Exception exception) when (exception is not (OperationCanceledException or McpException))
            {
                return Answer(request, exception);
            }
        }));
    }

    private static CallToolResult Answer(RequestContext<CallToolRequestParams> request, Exception exception)
    {
        var problem = ExceptionProblems.For(exception);
        var services = request.Services!;
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(ToolExceptions));
        var level = problem.Status >= StatusCodes.Status500InternalServerError ? LogLevel.Error : LogLevel.Warning;

        if (logger.IsEnabled(level))
        {
            logger.Log(level, exception, "Tool {Tool} failed with {Code}.", request.Params?.Name, problem.Code);
        }

        string? traceId = services.GetService<IHttpContextAccessor>()?.HttpContext?.TraceIdentifier;

        return ToolAnswer.Failure(problem.Code, problem.Detail, traceId);
    }
}
