namespace KRAFT.Results.Contracts.Platforms;

// The whole weigh-in of one lifter: an opener left out is cleared, as is a setting given as null.
public sealed record class WeighInCommand(decimal BodyWeight, IReadOnlyList<Opener> Openers, RackSettings Settings);
