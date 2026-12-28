using KRAFT.Results.Web.Client.Features.Displays;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Displays;

public sealed class LoaderDiscsTests
{
    [Fact]
    public void LabelsEachDisc_WithItsWeight_InIcelandicFormat()
    {
        // Act
        IReadOnlyList<LoaderDisc> side = LoaderDiscs.ForSide(104m);

        // Assert
        side.Select(d => d.Label).ShouldBe(["25", "10", "2,5", "1,25", "0,5", "0,25"]);
    }

    [Fact]
    public void WritesDarkOnTheLightDiscs_AndWhiteOnTheDarkOnes()
    {
        // Act
        IReadOnlyList<LoaderDisc> side = [.. LoaderDiscs.ForSide(105m), .. LoaderDiscs.ForSide(45m)];

        // Assert
        side.Select(d => (d.Weight, d.Ink)).ShouldBe([(25m, "#ffffff"), (15m, "#1a1a2e"), (10m, "#ffffff")]);
    }

    [Fact]
    public void Measures525Kilograms_AsTenDiscsOf25_TheSleevesAndGaps()
    {
        // Act
        IReadOnlyList<LoaderDisc> side = LoaderDiscs.ForSide(525m);

        // Assert
        side.Select(d => d.Weight).ShouldBe(Enumerable.Repeat(25m, 10));

        // 10 × 25 kg (5), sleeves 2 and 5, and 11 gaps of 0.5.
        LoaderDiscs.Width(side).ShouldBe(62.5, 0.0001);
    }
}
