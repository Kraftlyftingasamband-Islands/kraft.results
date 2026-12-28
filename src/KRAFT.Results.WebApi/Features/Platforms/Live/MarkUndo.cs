namespace KRAFT.Results.WebApi.Features.Platforms.Live;

// What a mark changed besides the attempt: the clock and lock it cleared, and whether it saved the weight IPF gave as
// the round's requested weight.
internal sealed record class MarkUndo(PlatformClock Clock, bool SavedGivenWeight);
