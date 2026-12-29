namespace KRAFT.Results.Contracts.Platforms;

// Openers: the lifts whose opener can still be changed in "Breyta" (no judged or skipped round 1, not the lift being
// lifted, none once withdrawn), with the weight handed in or null. Withdrawn: "Hættir keppni" took the lifter out of the rounds left. Marked holds the lifter's judged attempts in every lift.
public sealed record class PlatformTableRow(
    int ParticipationId,
    int? LotNo,
    string Name,
    IReadOnlyList<PlatformAttemptCell> Attempts,
    RackSettings Settings,
    bool Withdrawn,
    IReadOnlyList<PlatformMarkedAttempt> Marked,
    IReadOnlyList<PlatformOpener> Openers);
