using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Meets;

namespace KRAFT.Results.WebApi.Features.Participations;

// A place an admin types at a meet without automatic places (DOMAIN.md § Typed place).
internal readonly record struct TypedPlace
{
    internal const int Min = 1;
    internal const int Max = 99;

    private TypedPlace(int value) => Value = value;

    internal int Value { get; }

    internal static Result<TypedPlace> Create(int value) =>
        value is >= Min and <= Max ? new TypedPlace(value) : MeetErrors.PlaceOutOfRange;
}
