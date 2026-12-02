namespace AppTemplate.Api.Common.Caching;

internal static class CacheHeaderExtensions
{
    private const string _readDefault = "private, no-cache";
    private const string _noStore = "no-store";

    private static readonly string[] _varyTokens = ["Authorization", "Origin"];

    public static WebApplication UseApiCacheHeaders(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.Use((context, next) =>
        {
            context.Response.OnStarting(
                static state =>
                {
                    var httpContext = (HttpContext)state;
                    var response = httpContext.Response;

                    if (response.Headers.CacheControl.Count == 0)
                    {
                        bool noStore = httpContext.GetEndpoint()?.Metadata.GetMetadata<NoStoreAttribute>() is not null;

                        if (noStore)
                        {
                            response.Headers.CacheControl = _noStore;
                        }
                        else if (IsRead(httpContext.Request.Method))
                        {
                            response.Headers.CacheControl = _readDefault;
                        }
                    }

                    AddVaryTokens(response.Headers);

                    return Task.CompletedTask;
                },
                context);

            return next(context);
        });

        return app;
    }

    private static void AddVaryTokens(IHeaderDictionary headers)
    {
        var present = headers.Vary
            .SelectMany(static value => (value ?? string.Empty).Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        if (present.Contains("*"))
        {
            return;
        }

        foreach (string token in _varyTokens.Where(token => !present.Contains(token)))
        {
            headers.Append("Vary", token);
        }
    }

    private static bool IsRead(string method) => HttpMethods.IsGet(method) || HttpMethods.IsHead(method);
}
