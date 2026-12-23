using KRAFT.Results.Contracts.TeamCompetition;
using KRAFT.Results.WebApi.Features.TeamCompetition;

using Shouldly;

using static KRAFT.Results.WebApi.Features.TeamCompetition.TeamStandingsBuilder;

namespace KRAFT.Results.WebApi.UnitTests.Features.TeamCompetition.TeamCompetitionRace;

public sealed class BuildTests
{
    private const int SplitYear = 2026;
    private const int CombinedYear = 2012;
    private const string Club = "club";
    private const string Rival = "rival";

    private static readonly RaceMeet First = new(1, "first", "First", new DateOnly(SplitYear, 2, 1), true);
    private static readonly RaceMeet Second = new(2, "second", "Second", new DateOnly(SplitYear, 3, 1), true);
    private static readonly RaceMeet Third = new(3, "third", "Third", new DateOnly(SplitYear, 4, 1), true);

    [Fact]
    public void ReturnsOneSnapshotPerSelectableMeet_InStripOrder()
    {
        // Arrange
        RaceMeet unpublished = Second with { IsSelectable = false };
        List<TeamPointRow> rows = [Row(Club, "m", First, 12)];

        // Act
        TeamCompetitionResponse response = Build(SplitYear, [First, unpublished, Third], rows);

        // Assert
        response.Snapshots.Select(s => s.MeetSlug).ShouldBe(["first", "third"]);
    }

    [Fact]
    public void ListsEveryMeet_WithWhetherItIsSelectable()
    {
        // Arrange
        RaceMeet unpublished = Second with { IsSelectable = false };

        // Act
        TeamCompetitionResponse response = Build(SplitYear, [First, unpublished], []);

        // Assert
        response.Meets.Select(m => (m.Slug, m.IsSelectable)).ShouldBe([("first", true), ("second", false)]);
    }

    [Fact]
    public void SnapshotCountsOnlyMeetsUpToItsMeet()
    {
        // Arrange
        List<TeamPointRow> rows =
        [
            Row(Club, "m", First, 9),
            Row(Rival, "m", First, 12),
            Row(Club, "m", Second, 12),
            Row(Club, "m", Second, 8),
        ];

        // Act
        TeamCompetitionResponse response = Build(SplitYear, [First, Second], rows);

        // Assert
        response.Snapshots[0].Men.Select(s => (s.TeamSlug, s.Rank, s.TotalPoints)).ShouldBe([(Rival, 1, 12), (Club, 2, 9)]);
        response.Snapshots[1].Men.Select(s => (s.TeamSlug, s.Rank, s.TotalPoints)).ShouldBe([(Club, 1, 29), (Rival, 2, 12)]);
    }

    [Fact]
    public void LastSnapshotEqualsFinalStandings()
    {
        // Arrange
        List<TeamPointRow> rows =
        [
            Row(Club, "f", First, 12),
            Row(Rival, "f", Second, 12),
            Row(Club, "m", Second, 9),
        ];

        // Act
        TeamCompetitionResponse response = Build(SplitYear, [First, Second], rows);

        // Assert
        TeamCompetitionSnapshot last = response.Snapshots[^1];
        last.Women.Select(s => (s.TeamSlug, s.Rank, s.TotalPoints)).ShouldBe(response.Women.Select(s => (s.TeamSlug!, s.Rank, s.TotalPoints)));
        last.Men.Select(s => (s.TeamSlug, s.Rank, s.TotalPoints)).ShouldBe(response.Men.Select(s => (s.TeamSlug!, s.Rank, s.TotalPoints)));
    }

    [Fact]
    public void SharesRank_WhenTotalAndTieBreakCountsAreEqual()
    {
        // Arrange
        List<TeamPointRow> rows =
        [
            Row(Club, "m", First, 12),
            Row(Rival, "m", Second, 12),
        ];

        // Act
        TeamCompetitionResponse response = Build(SplitYear, [First, Second], rows);

        // Assert
        response.Snapshots[1].Men.Select(s => s.Rank).ShouldBe([1, 1]);
    }

    [Fact]
    public void BreaksTie_ByCountsOfHigherPlaces()
    {
        // Arrange
        List<TeamPointRow> rows =
        [
            Row(Club, "m", First, 9),
            Row(Club, "m", First, 9),
            Row(Rival, "m", First, 12),
            Row(Rival, "m", Second, 6),
        ];

        // Act
        TeamCompetitionResponse response = Build(SplitYear, [First, Second], rows);

        // Assert
        response.Snapshots[1].Men.Select(s => (s.TeamSlug, s.Rank)).ShouldBe([(Rival, 1), (Club, 2)]);
    }

    [Fact]
    public void MeetPointsAreTheCountedPointsAtTheSnapshotMeet_HighestFirst()
    {
        // Arrange
        List<TeamPointRow> rows =
        [
            Row(Club, "m", First, 12),
            Row(Club, "m", Second, 5),
            Row(Club, "m", Second, 12),
            Row(Club, "m", Second, 9),
            Row(Club, "m", Second, 8),
            Row(Club, "m", Second, 7),
            Row(Club, "m", Second, 6),
        ];

        // Act
        TeamCompetitionResponse response = Build(SplitYear, [First, Second], rows);

        // Assert
        response.Snapshots[1].Men.Single().MeetPoints.ShouldBe([12, 9, 8, 7, 6]);
    }

    [Fact]
    public void MeetPointsAreEmpty_WhenClubScoredNothingAtTheSnapshotMeet()
    {
        // Arrange
        List<TeamPointRow> rows =
        [
            Row(Club, "m", First, 12),
            Row(Rival, "m", Second, 12),
        ];

        // Act
        TeamCompetitionResponse response = Build(SplitYear, [First, Second], rows);

        // Assert
        response.Snapshots[1].Men.Single(s => s.TeamSlug == Club).MeetPoints.ShouldBeEmpty();
    }

    [Fact]
    public void PointsGivenSumsCountedPointsOverEveryTable()
    {
        // Arrange
        List<TeamPointRow> rows =
        [
            Row(Club, "f", First, 12),
            Row(Rival, "m", First, 9),
            .. Enumerable.Range(0, 6).Select(_ => Row(Club, "m", First, 1)),
        ];

        // Act
        TeamCompetitionResponse response = Build(SplitYear, [First, Second], rows);

        // Assert
        response.Meets.Select(m => m.PointsGiven).ShouldBe([12 + 9 + 5, 0]);
    }

    [Fact]
    public void SnapshotHoldsCombinedTable_BeforeGenderSplit()
    {
        // Arrange
        RaceMeet meet = First with { StartDate = new DateOnly(CombinedYear, 2, 1) };
        List<TeamPointRow> rows =
        [
            Row(Club, "f", meet, 12, CombinedYear),
            Row(Club, "m", meet, 9, CombinedYear),
        ];

        // Act
        TeamCompetitionResponse response = Build(CombinedYear, [meet], rows);

        // Assert
        TeamCompetitionSnapshot snapshot = response.Snapshots.Single();
        snapshot.Women.ShouldBeEmpty();
        snapshot.Combined.Single().MeetPoints.ShouldBe([12, 9]);
    }

    [Fact]
    public void CarriesWhetherTheSeasonIsFinal()
    {
        // Arrange

        // Act
        TeamCompetitionResponse response = WebApi.Features.TeamCompetition.TeamCompetitionRace.Build(SplitYear, true, [First], []);

        // Assert
        response.IsFinal.ShouldBeTrue();
    }

    private static TeamCompetitionResponse Build(int year, IReadOnlyList<RaceMeet> meets, IReadOnlyCollection<TeamPointRow> rows) =>
        WebApi.Features.TeamCompetition.TeamCompetitionRace.Build(year, false, meets, rows);

    private static TeamPointRow Row(string slug, string gender, RaceMeet meet, int points, int year = SplitYear) =>
        new(slug.GetHashCode(StringComparison.Ordinal), slug, slug, slug, null, gender, year, meet.MeetId, points);
}
