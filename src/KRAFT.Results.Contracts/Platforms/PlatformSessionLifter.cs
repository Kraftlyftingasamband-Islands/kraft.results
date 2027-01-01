namespace KRAFT.Results.Contracts.Platforms;

// Lifts holds every lift the meet contests, in meet order.
public sealed record class PlatformSessionLifter(
    int ParticipationId,
    int? LotNo,
    string Name,
    RackSettings Settings,
    bool Withdrawn,
    IReadOnlyList<PlatformSessionLift> Lifts);
