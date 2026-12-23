namespace KRAFT.Results.Web.Client.Features.Meets.Components.Entry;

// The page's view of every row's saves: what the status shows and what the leave warning asks about.
internal sealed class EntrySaveTracker
{
    private readonly Dictionary<object, Row> _rows = [];

    internal event Action? Changed;

    internal int Unsaved => _rows.Values.Sum(r => r.Counts.Unsaved);

    internal bool IsSaving => _rows.Values.Any(r => r.Counts.Sending > 0);

    internal bool CanRetry => _rows.Values.Any(r => r.Counts.RetriesUsedUp > 0);

    internal void Report(object row, EntrySaveCounts counts, Func<Task> retry)
    {
        if (_rows.TryGetValue(row, out Row? existing) && existing.Counts == counts)
        {
            return;
        }

        _rows[row] = new Row(counts, retry);
        Changed?.Invoke();
    }

    // A removed lifter's fields no longer count as unsaved.
    internal void Remove(object row)
    {
        if (_rows.Remove(row))
        {
            Changed?.Invoke();
        }
    }

    internal Task RetryAsync() =>
        Task.WhenAll(_rows.Values.Where(r => r.Counts.RetriesUsedUp > 0).Select(r => r.Retry()).ToList());

    private sealed record Row(EntrySaveCounts Counts, Func<Task> Retry);
}
