namespace KRAFT.Results.Contracts.Platforms;

// ClassKey is the same for every lifter of one class (gender, age category and weight class); ClassLabel names it.
public sealed record class PreparationLifter(
    string AthleteSlug,
    string Name,
    int? LotNo,
    string ClassKey,
    string ClassLabel);
