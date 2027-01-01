using System.Collections.Concurrent;
using System.Data.Common;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Participations.ResultCascade;

// Fails the query for a meet's ranking settings, which only the result cascade runs and which every scope reaches.
internal sealed class FailingResultCascadeInterceptor : DbCommandInterceptor
{
    private readonly ConcurrentQueue<DbContextId> _failedContexts = new();
    private Func<Exception> _failure = () => new InvalidOperationException("Simulated cascade failure");
    private int _remaining;

    public IReadOnlyCollection<DbContextId> FailedContexts => _failedContexts;

    public void FailNext(int count) => Volatile.Write(ref _remaining, count);

    public void FailNext(int count, Func<Exception> failure)
    {
        _failure = failure;
        FailNext(count);
    }

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<DbDataReader> result,
        CancellationToken cancellationToken = default)
    {
        if (command.CommandText.Contains("SELECT TOP(2) [m].[CalcPlaces], [m].[ResultModeId]", StringComparison.Ordinal)
            && Interlocked.Decrement(ref _remaining) >= 0)
        {
            _failedContexts.Enqueue(eventData.Context!.ContextId);
            throw _failure();
        }

        return ValueTask.FromResult(result);
    }
}
