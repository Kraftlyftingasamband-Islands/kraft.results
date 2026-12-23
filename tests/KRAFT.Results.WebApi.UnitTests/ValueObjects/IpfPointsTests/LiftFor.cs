using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.ValueObjects;

using Shouldly;

namespace KRAFT.Results.WebApi.UnitTests.ValueObjects.IpfPointsTests;

public sealed class LiftFor
{
    public static TheoryData<bool, string, bool, decimal, decimal> Cases => new()
    {
        { true, "m", false, 83m, 100m },
        { false, "m", false, 120m, 60m },
        { true, "f", false, 57m, 80m },
        { false, "f", false, 72m, 40m },
        { true, "m", true, 93m, 100m },
        { false, "m", true, 66m, 40m },
        { true, "f", true, 63m, 60m },
        { false, "f", true, 84m, 80m },
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public void GivesTheTargetPoints_WhenFedBackIntoCreate(bool isClassic, string gender, bool isBench, decimal bodyWeight, decimal points)
    {
        // Arrange
        Gender parsed = Gender.Parse(gender);
        MeetCategory category = isBench ? MeetCategory.Benchpress : MeetCategory.Powerlifting;

        // Act
        decimal lift = IpfPoints.LiftFor(isClassic, parsed, category, bodyWeight, points);

        // Assert
        IpfPoints.Create(isClassic, parsed, category, bodyWeight, lift).Value.ShouldBe(points, 0.0001m);
    }

    [Fact]
    public void ReturnsLiftThatMatchesThePublishedCoefficient()
    {
        // Arrange
        // IPF GL Coefficients 2020: classic men powerlifting a = 1199.72839, b = 1025.18162, c = 0.00921.
        decimal expected = 100m * (1199.72839m - (1025.18162m * (decimal)Math.Exp(-0.00921 * 83))) / 100m;

        // Act
        decimal lift = IpfPoints.LiftFor(true, Gender.Male, MeetCategory.Powerlifting, 83m, 100m);

        // Assert
        lift.ShouldBe(expected, 0.0001m);
    }
}
