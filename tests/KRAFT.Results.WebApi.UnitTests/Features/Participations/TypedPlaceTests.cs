using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Participations;

using Shouldly;

namespace KRAFT.Results.WebApi.UnitTests.Features.Participations;

public sealed class TypedPlaceTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(99)]
    public void Create_HoldsThePlace_WhenWithinRange(int value)
    {
        Result<TypedPlace> result = TypedPlace.Create(value);

        result.FromResult().Value.ShouldBe(value);
    }

    [Theory]
    [InlineData(int.MinValue)]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(100)]
    [InlineData(int.MaxValue)]
    public void Create_Fails_WhenOutOfRange(int value)
    {
        Result<TypedPlace> result = TypedPlace.Create(value);

        result.ShouldSatisfyAllConditions(
            () => result.IsFailure.ShouldBeTrue(),
            () => result.Error.Code.ShouldBe("Meets.PlaceOutOfRange"));
    }
}
