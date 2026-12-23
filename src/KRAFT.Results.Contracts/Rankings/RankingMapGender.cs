namespace KRAFT.Results.Contracts.Rankings;

public sealed record class RankingMapGender(
    string Gender,
    IReadOnlyList<RankingMapDot> Dots,
    IReadOnlyList<EqualPointsLine> Lines);
