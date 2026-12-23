namespace KRAFT.Results.Web.Client.Features.Meets.Components.Entry;

// Runs one lifter's saves one after another, so a later change never reaches the server before an earlier one.
internal sealed class AttemptSaveQueue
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
