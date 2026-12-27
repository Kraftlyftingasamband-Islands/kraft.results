namespace KRAFT.Results.Contracts.Platforms;

public sealed record class PlatformTableRow(int ParticipationId, int? LotNo, string Name, IReadOnlyList<PlatformAttemptCell> Attempts, RackSettings Settings);
