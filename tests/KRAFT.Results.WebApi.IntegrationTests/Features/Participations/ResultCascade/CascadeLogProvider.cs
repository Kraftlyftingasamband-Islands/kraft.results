using System.Collections.Concurrent;

using KRAFT.Results.WebApi.Features.Participations.ResultCascade;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Participations.ResultCascade;

// Keeps what CommittedResultCascade logs; EF Core logs the failing query in categories of its own.
internal sealed class CascadeLogProvider : ILoggerProvider
{
    private readonly ConcurrentQueue<Entry> _entries = new();

    public IReadOnlyCollection<Entry> Entries => _entries;

    public ILogger CreateLogger(string categoryName) =>
        categoryName == typeof(CommittedResultCascade).FullName ? new Logger(_entries) : NullLogger.Instance;

    public void Dispose()
    {
    }

    internal sealed record class Entry(LogLevel Level, Exception? Exception, object? Scope);

    private sealed class Logger(ConcurrentQueue<Entry> entries) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            object? scope = state is IEnumerable<KeyValuePair<string, object?>> values
                ? values.FirstOrDefault(v => v.Key == "Scope").Value
                : null;
            entries.Enqueue(new Entry(logLevel, exception, scope));
        }
    }
}
