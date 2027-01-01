namespace KRAFT.Results.Contracts.Records;

/// <param name="WeightClass">The slug of the weight class.</param>
/// <param name="Lift">The slug of the lift.</param>
/// <param name="Weight">The weight in kg, or null to remove the standard.</param>
public sealed record class RecordStandardEntry(string WeightClass, string Lift, decimal? Weight);
