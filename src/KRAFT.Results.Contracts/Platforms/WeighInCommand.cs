namespace KRAFT.Results.Contracts.Platforms;

// The whole weigh-in of one lifter: an opener left out is cleared, unless it is locked (WeighInLifter.LockedOpeners).
// Unlikely and missing openers are saved only when Confirmed. With Seen, the save is refused when the saved weigh-in has
// changed since it was read; without it nothing is compared.
public sealed record class WeighInCommand(decimal BodyWeight, IReadOnlyList<Opener> Openers, bool Confirmed = false, WeighInSeen? Seen = null);
