using KRAFT.Results.WebApi.Abstractions;

namespace KRAFT.Results.WebApi.Features.Platforms;

// A lifter's lot number ("rásnúmer") in a meet (DOMAIN.md § Lot number). Old results hold 0, which means none.
internal readonly record struct LotNumber
{
    private LotNumber(int value) => Value = value;

    internal int Value { get; }

    internal static Result<LotNumber> Create(int value) =>
        value >= 1 ? new LotNumber(value) : PreparationErrors.LotNumberMustBePositive;

    // The number a lifter added after the draw gets: one above the highest in the meet. Before the draw, none.
    internal static LotNumber? After(int highestInMeet) => highestInMeet > 0 ? new LotNumber(highestInMeet + 1) : null;

    internal static LotNumber FromStored(int value) => new(value);
}
