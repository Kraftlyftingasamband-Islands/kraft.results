using KRAFT.Results.Contracts.Clubs;

using Shouldly;

using static KRAFT.Results.WebApi.Features.TeamCompetition.TeamStandingsBuilder;

namespace KRAFT.Results.WebApi.UnitTests.Features.Clubs.ClubTeamStandings;

public sealed class ForTests
{
    private const int SplitYear = 2020;
    private const int CombinedYear = 2010;
    private const string Club = "club";
    private const string Rival = "rival";
    private const string Third = "third";

    [Fact]
    public void ReturnsOnlyTheGenderTheClubIsRankedIn()
    {
        // Arrange
        List<TeamPointRow> rows =
        [
            Row(Club, "f", SplitYear, 9),
            Row(Rival, "f", SplitYear, 12),
            Row(Third, "f", SplitYear, 8),
            Row(Rival, "m", SplitYear, 12),
        ];

        // Act
        List<ClubSeasonStanding> standings = WebApi.Features.Clubs.ClubTeamStandings.For(Club, SplitYear, rows);

        // Assert
        standings.ShouldBe([new ClubSeasonStanding(ClubSeasonStanding.Women, 2, 3, 9)]);
    }

    [Fact]
    public void ReturnsWomenThenMen_WhenRankedInBoth()
    {
        // Arrange
        List<TeamPointRow> rows =
        [
            Row(Club, "m", SplitYear, 12),
            Row(Club, "f", SplitYear, 9),
            Row(Rival, "f", SplitYear, 12),
        ];

        // Act
        List<ClubSeasonStanding> standings = WebApi.Features.Clubs.ClubTeamStandings.For(Club, SplitYear, rows);

        // Assert
        standings.ShouldBe([
            new ClubSeasonStanding(ClubSeasonStanding.Women, 2, 2, 9),
            new ClubSeasonStanding(ClubSeasonStanding.Men, 1, 1, 12),
        ]);
    }

    [Fact]
    public void ReturnsOneCombinedEntry_BeforeGenderSplit()
    {
        // Arrange
        List<TeamPointRow> rows =
        [
            Row(Club, "f", CombinedYear, 12),
            Row(Club, "m", CombinedYear, 9),
            Row(Rival, "m", CombinedYear, 12),
        ];

        // Act
        List<ClubSeasonStanding> standings = WebApi.Features.Clubs.ClubTeamStandings.For(Club, CombinedYear, rows);

        // Assert
        standings.ShouldBe([new ClubSeasonStanding(ClubSeasonStanding.Combined, 1, 2, 21)]);
    }

    [Fact]
    public void SharesFirstPlace_WhenTied()
    {
        // Arrange
        List<TeamPointRow> rows =
        [
            Row(Club, "m", SplitYear, 12),
            Row(Rival, "m", SplitYear, 12),
        ];

        // Act
        List<ClubSeasonStanding> standings = WebApi.Features.Clubs.ClubTeamStandings.For(Club, SplitYear, rows);

        // Assert
        standings.ShouldBe([new ClubSeasonStanding(ClubSeasonStanding.Men, 1, 2, 12)]);
    }

    [Fact]
    public void ReturnsNoEntry_WhenClubHasNoTeamPoints()
    {
        // Arrange
        List<TeamPointRow> rows = [Row(Rival, "f", SplitYear, 12)];

        // Act
        List<ClubSeasonStanding> standings = WebApi.Features.Clubs.ClubTeamStandings.For(Club, SplitYear, rows);

        // Assert
        standings.ShouldBeEmpty();
    }

    private static TeamPointRow Row(string slug, string gender, int year, int points) =>
        new(slug.GetHashCode(StringComparison.Ordinal), slug, slug, slug, null, gender, year, 1, points);
}
