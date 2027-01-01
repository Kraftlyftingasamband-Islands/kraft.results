namespace KRAFT.Results.Contracts.Records;

/// <param name="Weight">The standard's weight in kg, or null when the slot has no standard above 0 kg.</param>
/// <param name="Athlete">The lifter the standard credits, or null when it credits none.</param>
public sealed record class RecordStandard(
    string WeightCategory,
    string WeightCategorySlug,
    string Lift,
    decimal? Weight,
    string? Athlete);
