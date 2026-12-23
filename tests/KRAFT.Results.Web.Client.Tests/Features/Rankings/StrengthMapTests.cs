using AngleSharp.Dom;

using Bunit;

using KRAFT.Results.Contracts.Rankings;
using KRAFT.Results.Web.Client.Features.Rankings;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Rankings;

public sealed class StrengthMapTests : IDisposable
{
    private const string WidePoints = ".map-svg--wide .map-pt";
    private const string Caption = "Hver punktur er keppandi. Punktur ofan við línu fær fleiri stig en línan segir. IPF miðar 100 stig við meðalárangur afreksfólks á alþjóðavísu í hverri líkamsþyngd.";

    private readonly BunitContext _context = new();

    [Fact]
    public void PlotsADotPerLifter()
    {
        // Act
        IRenderedComponent<StrengthMap> cut = Render(Map(Dot(1), Dot(2), Dot(5)));

        // Assert
        cut.FindAll(WidePoints).Count.ShouldBe(3);
    }

    [Fact]
    public void NamesTheGenderInTheHeading()
    {
        // Act
        IRenderedComponent<StrengthMap> cut = Render(Map(Dot(1)) with { Gender = "f" });

        // Assert
        cut.Find("h2").TextContent.ShouldBe("Konur");
    }

    [Fact]
    public void DrawsADashedLabelledLinePerTarget()
    {
        // Act
        IRenderedComponent<StrengthMap> cut = Render(Map(Dot(1)));

        // Assert
        cut.FindAll(".map-svg--wide .map-line").Count.ShouldBe(2);
        cut.FindAll(".map-svg--wide .map-line-label").Select(l => l.TextContent).ShouldBe(["40", "60"]);
    }

    [Fact]
    public void LeavesOutTheLinesPart_AboveTheTopOfTheChart()
    {
        // Arrange
        RankingMapGender map = Map(Dot(1, result: 200m)) with
        {
            Lines = [Line(40, (80m, 150m), (90m, 180m), (100m, 900m))],
        };

        // Act
        IRenderedComponent<StrengthMap> cut = Render(map);

        // Assert
        cut.Find(".map-svg--wide .map-line").GetAttribute("points")!.Split(' ').Length.ShouldBe(2);
    }

    [Fact]
    public void ColoursTheTopThreeWithMedals()
    {
        // Act
        IRenderedComponent<StrengthMap> cut = Render(Map(Dot(1), Dot(2), Dot(3), Dot(4)));

        // Assert
        Dots(cut).Select(d => d.GetAttribute("class")).ShouldBe(
        [
            "map-dot",
            "map-dot map-dot--bronze",
            "map-dot map-dot--silver",
            "map-dot map-dot--gold",
        ]);
    }

    [Fact]
    public void DrawsTheBetterRankOnTop()
    {
        // Act
        IRenderedComponent<StrengthMap> cut = Render(Map(Dot(7), Dot(2), Dot(4)));

        // Assert
        cut.FindAll(WidePoints).Select(p => p.GetAttribute("data-rank")).ShouldBe(["7", "4", "2"]);
    }

    [Fact]
    public void ShowsTheCaption_WhenNoDotIsSelected()
    {
        // Act
        IRenderedComponent<StrengthMap> cut = Render(Map(Dot(1)));

        // Assert
        cut.Find(".map-caption").TextContent.ShouldBe(Caption);
    }

    [Fact]
    public void ShowsNameWeightsAndPoints_WhenADotIsSelected()
    {
        // Act
        IRenderedComponent<StrengthMap> cut = Render(Map(Dot(1, name: "Anna Jónsdóttir", result: 457.5m, bodyWeight: 63.25m, points: 91.2m)), highlightedRank: 1);

        // Assert
        cut.Find(".map-caption").TextContent.ShouldBe("Anna Jónsdóttir457,5 kg við 63,25 kg, 91,20 stig");
        cut.Find($"{WidePoints} .map-dot").ClassList.ShouldContain("map-dot--hot");
    }

    [Fact]
    public void KeepsTheCaption_WhenTheSelectedLifterIsNotOnThisMap()
    {
        // Act
        IRenderedComponent<StrengthMap> cut = Render(Map(Dot(1)), highlightedRank: 9);

        // Assert
        cut.Find(".map-caption").TextContent.ShouldBe(Caption);
    }

    [Theory]
    [InlineData("mouseenter")]
    [InlineData("focus")]
    [InlineData("click")]
    public void SelectsTheDot_WhenPointedAtFocusedOrTapped(string eventName)
    {
        // Arrange
        int? selected = null;
        IRenderedComponent<StrengthMap> cut = Render(Map(Dot(1), Dot(2)), onChanged: rank => selected = rank);

        // Act
        cut.FindAll(WidePoints).Single(p => p.GetAttribute("data-rank") == "2").TriggerEvent($"on{eventName}", EventArgs.Empty);

        // Assert
        selected.ShouldBe(2);
    }

    [Theory]
    [InlineData("mouseleave")]
    [InlineData("blur")]
    public void ClearsTheSelection_WhenThePointerOrFocusLeaves(string eventName)
    {
        // Arrange
        int? selected = 2;
        IRenderedComponent<StrengthMap> cut = Render(Map(Dot(2)), highlightedRank: 2, onChanged: rank => selected = rank);

        // Act
        cut.Find(WidePoints).TriggerEvent($"on{eventName}", EventArgs.Empty);

        // Assert
        selected.ShouldBeNull();
    }

    public void Dispose() => _context.Dispose();

    private static IReadOnlyList<IElement> Dots(IRenderedComponent<StrengthMap> cut) =>
        cut.FindAll($"{WidePoints} .map-dot");

    private static RankingMapDot Dot(int rank, string? name = null, decimal? result = null, decimal? bodyWeight = null, decimal? points = null) =>
        new(rank, name ?? $"Keppandi {rank}", $"keppandi-{rank}", result ?? 500m - rank, bodyWeight ?? 80m + rank, points ?? 90m - rank);

    private static EqualPointsLine Line(int points, params (decimal BodyWeight, decimal Result)[] path) =>
        new(points, path.Select(p => new EqualPointsLinePoint(p.BodyWeight, p.Result)).ToList());

    private static RankingMapGender Map(params RankingMapDot[] dots) => new(
        "m",
        dots,
        [
            Line(40, (70m, 200m), (80m, 220m), (90m, 240m)),
            Line(60, (70m, 300m), (80m, 330m), (90m, 360m)),
        ]);

    private IRenderedComponent<StrengthMap> Render(RankingMapGender map, int? highlightedRank = null, Action<int?>? onChanged = null) =>
        _context.Render<StrengthMap>(parameters => parameters
            .Add(p => p.Map, map)
            .Add(p => p.HighlightedRank, highlightedRank)
            .Add(p => p.HighlightedRankChanged, (int? rank) => onChanged?.Invoke(rank)));
}
