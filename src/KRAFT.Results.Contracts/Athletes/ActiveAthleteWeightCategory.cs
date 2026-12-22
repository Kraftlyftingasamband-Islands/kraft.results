namespace KRAFT.Results.Contracts.Athletes;

// Order is the class's upper weight limit, so classes sort by weight with a plus class last.
public sealed record class ActiveAthleteWeightCategory(
    string Slug,
    string Title,
    decimal Order);
