namespace KRAFT.Results.Web.Client;

// Runs work one item after another, in the order it was added, so a later request never reaches the server before an
// earlier one: one lifter's attempt saves, or the approvals of lifters' requests. Work that throws stops the loop, so
// each item handles its own failures.
internal sealed class SerialWorkQueue
{
    private readonly Queue<Func<Task>> _work = new();
    private bool _running;

    internal async Task EnqueueAsync(Func<Task> work)
    {
        _work.Enqueue(work);

        if (_running)
        {
            return;
        }

        _running = true;

        try
        {
            while (_work.TryDequeue(out Func<Task>? next))
            {
                await next();
            }
        }
        finally
        {
            _running = false;
        }
    }
}
