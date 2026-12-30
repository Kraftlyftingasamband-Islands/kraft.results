namespace KRAFT.Results.Contracts.Platforms;

// The whole weigh-in of one lifter: an opener left out is cleared, unless it is locked (WeighInLifter.LockedOpeners).
public sealed record class WeighInCommand(decimal BodyWeight, IReadOnlyList<Opener> Openers);
