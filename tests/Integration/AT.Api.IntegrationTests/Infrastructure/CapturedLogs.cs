using Microsoft.Extensions.Logging;

namespace AppTemplate.Api.IntegrationTests.Infrastructure;

public sealed record LogRecord(
    string Category,
    LogLevel Level,
    string Message,
    IReadOnlyDictionary<string, string?> Scope)
{
    public bool Carries(string value, StringComparison comparison = StringComparison.Ordinal) =>
        Message.Contains(value, comparison) || Scope.Values.Any(scoped => scoped?.Contains(value, comparison) == true);
}

public sealed class CapturedLogs
{
    public const string RequestLogCategory = "Microsoft.AspNetCore.HttpLogging.HttpLoggingMiddleware";

    private const int _maxRecords = 20_000;

    private readonly object _gate = new();
    private readonly List<LogRecord> _records = [];

    public void Record(LogRecord record)
    {
        lock (_gate)
        {
            if (_records.Count < _maxRecords)
            {
                _records.Add(record);
            }
        }
    }

    public IReadOnlyList<LogRecord> Snapshot()
    {
        lock (_gate)
        {
            return [.. _records];
        }
    }

    public void Clear()
    {
        lock (_gate)
        {
            _records.Clear();
        }
    }
}

internal sealed class CapturingLoggerProvider(CapturedLogs captured) : ILoggerProvider, ISupportExternalScope
{
    private IExternalScopeProvider _scopes = new LoggerExternalScopeProvider();

    public ILogger CreateLogger(string categoryName) => new CapturingLogger(categoryName, captured, this);

    public void SetScopeProvider(IExternalScopeProvider scopeProvider) => _scopes = scopeProvider;

    public void Dispose()
    {
    }

    private sealed class CapturingLogger(string category, CapturedLogs captured, CapturingLoggerProvider provider)
        : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => provider._scopes.Push(state);

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            ArgumentNullException.ThrowIfNull(formatter);

            captured.Record(new LogRecord(category, logLevel, formatter(state, exception), CurrentScope()));
        }

        private Dictionary<string, string?> CurrentScope()
        {
            var scope = new Dictionary<string, string?>(StringComparer.Ordinal);

            provider._scopes.ForEachScope(
                static (state, values) =>
                {
                    if (state is IEnumerable<KeyValuePair<string, object?>> pairs)
                    {
                        foreach (var pair in pairs)
                        {
                            values[pair.Key] = pair.Value?.ToString();
                        }
                    }
                },
                scope);

            return scope;
        }
    }
}
