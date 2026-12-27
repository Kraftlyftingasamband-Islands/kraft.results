namespace KRAFT.Results.Contracts.Platforms;

// Withdrawn: "Hættir keppni" took the lifter out of the rounds left. Marked holds the lifter's judged attempts in every lift.
public sealed record class PlatformTableRow(
    int ParticipationId,
    int? LotNo,
    string Name,
    IReadOnlyList<PlatformAttemptCell> Attempts,
    RackSettings Settings,
    bool Withdrawn,
    IReadOnlyList<PlatformMarkedAttempt> Marked);
