namespace KRAFT.Results.Contracts.Platforms;

// The planned run of a session on one platform: each lift, in lifting order, from the start of the platform's first group
// to the end of its last.
public sealed record class PreparationTimeline(int PlatformNumber, IReadOnlyList<PreparationLift> Lifts);
