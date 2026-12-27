namespace KRAFT.Results.WebApi.Features.Platforms.Live;

// IsGiven: no weight was handed in, so the lifter is ordered by the weight IPF gives.
internal sealed record class RoundEntry(OrderLifter Lifter, decimal Weight, bool IsGiven)
{
    internal LiftSlot Slot(OrderPosition position) => new(Lifter.ParticipationId, position.Discipline, position.Round);
}
