using KRAFT.Results.Contracts.Rankings;
using KRAFT.Results.WebApi.Features.Rankings;
using KRAFT.Results.WebApi.Features.Rankings.GetMap;

using Shouldly;

namespace KRAFT.Results.WebApi.UnitTests.Features.Rankings;

public sealed class RankingMapTests
{
    private int _athleteId;

    [Fact]
    public void ShowsWomenFirst_ThenMen()
    {
        // Arrange
        List<RankedRow> ranked = Rank(Row("m", 83m, 700m), Row("f", 63m, 450m));

        // Act
        IReadOnlyList<RankingMapGender> maps = RankingMap.Build(ranked, RankingDiscipline.Total, isClassic: true, allYears: false);

        // Assert
        maps.Select(m => m.Gender).ShouldBe(["f", "m"]);
    }

    [Fact]
    public void LeavesOutGender_WhenNoLifterIsPlotted()
    {
        // Arrange
        List<RankedRow> ranked = Rank(Row("m", 83m, 700m), Row("f", 63m, 450m, showBodyWeight: false));

        // Act
        IReadOnlyList<RankingMapGender> maps = RankingMap.Build(ranked, RankingDiscipline.Total, isClassic: true, allYears: false);

        // Assert
        maps.ShouldHaveSingleItem().Gender.ShouldBe("m");
    }

    [Fact]
    public void LeavesOutLifter_WhenMeetHidesBodyWeight_AndKeepsTheListRank()
    {
        // Arrange
        List<RankedRow> ranked = Rank(Row("m", 83m, 800m, showBodyWeight: false), Row("m", 93m, 700m));

        // Act
        IReadOnlyList<RankingMapGender> maps = RankingMap.Build(ranked, RankingDiscipline.Total, isClassic: true, allYears: false);

        // Assert
        RankingMapDot dot = maps.ShouldHaveSingleItem().Dots.ShouldHaveSingleItem();
        dot.Rank.ShouldBe(2);
        dot.BodyWeight.ShouldBe(93m);
        dot.Result.ShouldBe(700m);
    }

    [Fact]
    public void KeepsTheTop200AcrossGenders_WhenAllYears()
    {
        // Arrange
        List<RankedRow> ranked = Rank(Enumerable.Range(0, 201)
            .Select(i => Row(i % 2 == 0 ? "m" : "f", 80m, 900m - i))
            .ToArray());

        // Act
        IReadOnlyList<RankingMapGender> maps = RankingMap.Build(ranked, RankingDiscipline.Total, isClassic: true, allYears: true);

        // Assert
        List<int> ranks = maps.SelectMany(m => m.Dots).Select(d => d.Rank).Order().ToList();
        ranks.Count.ShouldBe(200);
        ranks[^1].ShouldBe(200);
    }

    [Fact]
    public void CountsOnlyPlottedLiftersTowardsTheCap_WhenAllYears()
    {
        // Arrange
        List<RankedRow> ranked = Rank(
        [
            Row("m", 80m, 1000m, showBodyWeight: false),
            .. Enumerable.Range(0, 200).Select(i => Row("m", 80m, 900m - i)),
        ]);

        // Act
        IReadOnlyList<RankingMapGender> maps = RankingMap.Build(ranked, RankingDiscipline.Total, isClassic: true, allYears: true);

        // Assert
        maps.ShouldHaveSingleItem().Dots.Count.ShouldBe(200);
    }

    [Fact]
    public void KeepsEveryLifter_WhenAYearIsChosen()
    {
        // Arrange
        List<RankedRow> ranked = Rank(Enumerable.Range(0, 201).Select(i => Row("m", 80m, 900m - i)).ToArray());

        // Act
        IReadOnlyList<RankingMapGender> maps = RankingMap.Build(ranked, RankingDiscipline.Total, isClassic: true, allYears: false);

        // Assert
        maps.ShouldHaveSingleItem().Dots.Count.ShouldBe(201);
    }

    [Theory]
    [InlineData("total", new[] { 40, 60, 80, 100 })]
    [InlineData("bench", new[] { 40, 60, 80, 100 })]
    [InlineData("squat", new[] { 20, 30, 40 })]
    [InlineData("deadlift", new[] { 20, 30, 40 })]
    public void DrawsLinesForTheDisciplinesTargets(string discipline, int[] expected)
    {
        // Arrange
        List<RankedRow> ranked = Rank(Row("m", 83m, 250m));

        // Act
        IReadOnlyList<RankingMapGender> maps = RankingMap.Build(ranked, RankingDisciplineParser.Parse(discipline), isClassic: true, allYears: false);

        // Assert
        maps.ShouldHaveSingleItem().Lines.Select(l => l.Points).ShouldBe(expected);
    }

    [Fact]
    public void SamplesLinesEveryKilo_FromTheLowestToTheHighestBodyWeightRoundedToTen()
    {
        // Arrange
        List<RankedRow> ranked = Rank(Row("m", 66.4m, 600m), Row("m", 104.2m, 800m));

        // Act
        IReadOnlyList<RankingMapGender> maps = RankingMap.Build(ranked, RankingDiscipline.Total, isClassic: true, allYears: false);

        // Assert
        IReadOnlyList<EqualPointsLinePoint> path = maps.ShouldHaveSingleItem().Lines[0].Path;
        path[0].BodyWeight.ShouldBe(60m);
        path[^1].BodyWeight.ShouldBe(110m);
        path.Count.ShouldBe(51);
    }

    [Fact]
    public void PadsTheRangeByTenOnEachSide_WhenEveryLifterHasOneBodyWeight()
    {
        // Arrange
        List<RankedRow> ranked = Rank(Row("f", 61.3m, 400m), Row("f", 61.3m, 420m));

        // Act
        IReadOnlyList<RankingMapGender> maps = RankingMap.Build(ranked, RankingDiscipline.Total, isClassic: true, allYears: false);

        // Assert
        IReadOnlyList<EqualPointsLinePoint> path = maps.ShouldHaveSingleItem().Lines[0].Path;
        path[0].BodyWeight.ShouldBe(50m);
        path[^1].BodyWeight.ShouldBe(80m);
    }

    [Fact]
    public void StartsLinesAtTheFormulasMinimum_AndStillPlotsALifterBelowIt()
    {
        // Arrange
        List<RankedRow> ranked = Rank(Row("m", 32m, 150m), Row("m", 60m, 400m));

        // Act
        IReadOnlyList<RankingMapGender> maps = RankingMap.Build(ranked, RankingDiscipline.Total, isClassic: true, allYears: false);

        // Assert
        RankingMapGender map = maps.ShouldHaveSingleItem();
        map.Lines[0].Path[0].BodyWeight.ShouldBe(40m);
        map.Dots.ShouldContain(d => d.BodyWeight == 32m && d.IpfPoints == 0m);
    }

    [Fact]
    public void LineResultsScoreTheLinesPoints()
    {
        // Arrange
        List<RankedRow> ranked = Rank(Row("m", 83m, 700m), Row("m", 105m, 800m));

        // Act
        IReadOnlyList<RankingMapGender> maps = RankingMap.Build(ranked, RankingDiscipline.Total, isClassic: true, allYears: false);

        // Assert
        EqualPointsLine line = maps.ShouldHaveSingleItem().Lines.Single(l => l.Points == 100);
        foreach (EqualPointsLinePoint point in line.Path)
        {
            Row("m", point.BodyWeight, point.Result).Points(RankingDiscipline.Total).ShouldBe(100m, 0.01m);
        }
    }

    private static List<RankedRow> Rank(params RankingRow[] rows) => rows.RankBestPerAthlete(RankingDiscipline.Total);

    private RankingRow Row(string gender, decimal bodyWeight, decimal total, bool showBodyWeight = true)
    {
        int id = ++_athleteId;
        return new RankingRow(
            id,
            $"Athlete {id}",
            $"athlete-{id}",
            null,
            null,
            null,
            gender,
            total * 0.35m,
            total * 0.25m,
            total * 0.4m,
            total,
            bodyWeight,
            showBodyWeight,
            true,
            "meet",
            "Meet",
            new DateTime(2024, 3, 1, 0, 0, 0, DateTimeKind.Unspecified));
    }
}
