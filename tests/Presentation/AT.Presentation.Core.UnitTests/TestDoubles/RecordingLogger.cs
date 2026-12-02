using Microsoft.Extensions.Logging;

namespace AppTemplate.Presentation.Core.UnitTests.TestDoubles;

internal sealed class RecordingLogger<TCategoryName> : ILogger<TCategoryName>
{
    private readonly List<LoggedEntry> _entries = [];

    internal IReadOnlyList<LoggedEntry> Entries
    {
        get
        {
            lock (_entries)
            {
                return [.. _entries];
            }
        }
    }

    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(
        LogLevel logLevel,
        EventId eventId,
        TState state,
        Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        ArgumentNullException.ThrowIfNull(formatter);

        lock (_entries)
        {
            _entries.Add(new LoggedEntry(logLevel, formatter(state, exception)));
        }
    }
}

internal sealed record LoggedEntry(LogLevel Level, string Message);
