namespace KRAFT.Results.Contracts.Platforms;

// A lifter's saved weigh-in as the form last read it. BodyWeight is null for a lifter not weighed in.
public sealed record class WeighInSeen(decimal? BodyWeight, IReadOnlyList<Opener> Openers);
