using System.Text.Json.Nodes;

using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.WebApi.Features.Platforms.Live;

using Shouldly;

namespace KRAFT.Results.WebApi.UnitTests.Features.Platforms;

public sealed class RackCorrectionTests
{
    // The JSON of a correction as the table stored it before the lift-off existed.
    private const string StoredBefore = """
        {"squatRackHeight":10,"squatRackPosition":2,"squatNote":null,"benchRackHeight":8,"benchSafetyHeight":4,"benchBlocksCm":null,"benchNote":null}
        """;

    private const string StoredAfter = """
        {"squatRackHeight":12,"squatRackPosition":2,"squatNote":null,"benchRackHeight":8,"benchSafetyHeight":4,"benchBlocksCm":null,"benchNote":null}
        """;

    [Fact]
    public void ReadsAnActionStoredWithoutALiftOff_AsHavingOne()
    {
        // Act
        RackCorrection correction = RackCorrection.Of(Action(StoredBefore, StoredAfter));

        // Assert
        correction.Before.ShouldBe(new RackSettings(10, SquatRackPosition.LeftIn, null, 8, 4, null, null, BenchLiftOff: true));
        correction.After.ShouldBe(new RackSettings(12, SquatRackPosition.LeftIn, null, 8, 4, null, null, BenchLiftOff: true));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void UndoOfAnActionStoredWithoutALiftOff_KeepsTheCurrentOne(bool current)
    {
        // Arrange
        RackCorrection correction = RackCorrection.Of(Action(StoredBefore, StoredAfter));

        // Act
        RackSettings undone = correction.UndoneIn(new RackSettings(12, SquatRackPosition.LeftIn, null, 8, 4, null, null, current));

        // Assert
        undone.ShouldBe(new RackSettings(10, SquatRackPosition.LeftIn, null, 8, 4, null, null, current));
    }

    private static PlatformAction Action(string before, string after) =>
        PlatformAction.Create(1, PlatformActionKind.CorrectRack, null, 1, 1, JsonNode.Parse(before), JsonNode.Parse(after), [], "seed", DateTime.UnixEpoch);
}
