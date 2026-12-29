namespace KRAFT.Results.WebApi.Features.Platforms;

// The weigh-in of every group in a part of the day, set from the part's earliest start. The equipment check has no time
// of its own: it is done before or during the weigh-in (DOMAIN.md § Schedule).
internal sealed record class PreparationTimes(DateTime WeighInFrom, DateTime WeighInTo)
{
    private static readonly TimeSpan WeighInOpensBefore = TimeSpan.FromHours(2);
    private static readonly TimeSpan WeighInClosesBefore = TimeSpan.FromMinutes(30);

    internal static PreparationTimes Before(DateTime partStart) =>
        new(partStart - WeighInOpensBefore, partStart - WeighInClosesBefore);
}
