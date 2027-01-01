namespace KRAFT.Results.WebApi.Features.Participations.ResultCascade;

// Recalculates after a committed save. The edit is stored whatever happens here, so the caller's cancellation does not
// stop the run, and a failure is logged instead of being answered as if the save had failed.
internal sealed class CommittedResultCascade(IServiceScopeFactory serviceScopeFactory, ILogger<CommittedResultCascade> logger)
{
    private readonly IServiceScopeFactory _serviceScopeFactory = serviceScopeFactory;
    private readonly ILogger<CommittedResultCascade> _logger = logger;

    internal async Task RunAsync(CascadeScope scope)
    {
#pragma warning disable CA1031 // A failed recalculation must not change the answer to a save that succeeded
        try
        {
            await RunOnceAsync(scope);
            return;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Result cascade for {Scope} failed; running it once more", scope);
        }

        try
        {
            await RunOnceAsync(scope);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Result cascade for {Scope} failed twice; its results are out of date", scope);
        }
#pragma warning restore CA1031
    }

    // A new scope per try, so a DbContext an earlier failure left dirty is never reused.
    private async Task RunOnceAsync(CascadeScope scope)
    {
        await using AsyncServiceScope serviceScope = _serviceScopeFactory.CreateAsyncScope();
        ParticipationResultCascade cascade = serviceScope.ServiceProvider.GetRequiredService<ParticipationResultCascade>();

        await cascade.RunAsync(scope, CancellationToken.None);
    }
}
