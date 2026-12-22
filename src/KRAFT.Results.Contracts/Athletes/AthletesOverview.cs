namespace KRAFT.Results.Contracts.Athletes;

public sealed record class AthletesOverview(
    int ActiveFromYear,
    IReadOnlyList<ActiveAthlete> Athletes,
    int AthleteCount,
    IReadOnlyList<AthleteLetterCount> Letters);
