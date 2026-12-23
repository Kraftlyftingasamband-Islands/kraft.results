namespace KRAFT.Results.Contracts.Rankings;

/// <param name="Genders">One map per gender with at least one plotted lifter, women first.</param>
/// <param name="Year">The year the map covers, or null for all years.</param>
public sealed record class RankingMapResponse(IReadOnlyList<RankingMapGender> Genders, int? Year);
