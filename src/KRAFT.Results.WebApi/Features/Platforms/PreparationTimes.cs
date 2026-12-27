namespace KRAFT.Results.WebApi.Features.Platforms;

// The weigh-in and the equipment check of every group in a part of the day, set from the part's earliest start.
internal sealed record class PreparationTimes(DateTime WeighInFrom, DateTime WeighInTo, DateTime EquipmentCheckFrom, DateTime EquipmentCheckTo)
{
    private static readonly TimeSpan WeighInOpensBefore = TimeSpan.FromHours(2);
    private static readonly TimeSpan WeighInClosesBefore = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan CheckOpensAfterWeighIn = TimeSpan.FromMinutes(15);

    internal static PreparationTimes Before(DateTime partStart)
    {
        DateTime weighInFrom = partStart - WeighInOpensBefore;
        DateTime weighInTo = partStart - WeighInClosesBefore;
        return new PreparationTimes(weighInFrom, weighInTo, weighInFrom + CheckOpensAfterWeighIn, weighInTo);
    }
}
