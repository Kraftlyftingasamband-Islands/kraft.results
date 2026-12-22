using Bunit;

using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.TeamCompetition;
using KRAFT.Results.Web.Client.Features.Meets.Components.TeamStandings;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Meets;

public sealed class MeetTeamStandingsTests : IDisposable
{
    private readonly BunitContext _context = new();

    public MeetTeamStandingsTests()
    {
        _context.Services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
    }

    [Fact]
    public void GenderSplit_RendersWomenAndMenListsWithHeadings()
    {
        // Arrange
        MeetTeamPointsResponse standings = new(
            true,
            [Make(1, "Ármann", 54)],
            [Make(1, "Massi", 36), Make(2, "KA", 7)],
            []);

        // Act
        IRenderedComponent<MeetTeamStandings> cut = Render(standings, false);

        // Assert
        cut.FindAll("h3").Select(h => h.TextContent).ShouldBe(["Konur", "Karlar"]);
        cut.FindAll("ol.standings-rows").Count.ShouldBe(2);
        cut.FindAll(".standings-row").Count.ShouldBe(3);
    }

    [Fact]
    public void GenderSplit_OmitsGenderWithoutStandings()
    {
        // Arrange
        MeetTeamPointsResponse standings = new(true, [], [Make(1, "Massi", 36)], []);

        // Act
        IRenderedComponent<MeetTeamStandings> cut = Render(standings, false);

        // Assert
        cut.FindAll("h3").Select(h => h.TextContent).ShouldBe(["Karlar"]);
    }

    [Fact]
    public void GenderSplit_ShowsEmptyMessage_WhenBothEmpty()
    {
        // Act
        IRenderedComponent<MeetTeamStandings> cut = Render(new MeetTeamPointsResponse(true, [], [], []), false);

        // Assert
        cut.Find(".empty-section").TextContent.ShouldBe("Engar niðurstöður.");
    }

    [Fact]
    public void PreGenderSplit_RendersOneCombinedListWithoutHeadings()
    {
        // Arrange
        MeetTeamPointsResponse standings = new(false, [], [], [Make(1, "Ármann", 20), Make(2, "Massi", 10)]);

        // Act
        IRenderedComponent<MeetTeamStandings> cut = Render(standings, true);

        // Assert
        cut.FindAll("h3").Count.ShouldBe(0);
        cut.FindAll("ol.standings-rows").Count.ShouldBe(1);
        cut.FindAll(".standings-row").Count.ShouldBe(2);
    }

    [Fact]
    public void Row_ShowsRankLogoLinkedNameAndPoints()
    {
        // Arrange
        MeetTeamPointsResponse standings = new(false, [], [], [Make(4, "Ármann", 54)]);

        // Act
        IRenderedComponent<MeetTeamStandings> cut = Render(standings, true);

        // Assert
        AngleSharp.Dom.IElement row = cut.Find(".standings-row");
        row.QuerySelector(".standings-rank")!.TextContent.ShouldBe("4");
        row.QuerySelector(".team-logo").ShouldNotBeNull();
        row.QuerySelector("a.standings-name")!.GetAttribute("href").ShouldBe("/teams/club-4-54");
        row.QuerySelector("a.standings-name")!.TextContent.ShouldBe("Ármann");
        row.QuerySelector(".standings-points")!.TextContent.ShouldBe("54");
    }

    [Fact]
    public void Row_RendersPlainName_WhenClubHasNoSlug()
    {
        // Arrange
        MeetTeamPointsResponse standings = new(
            false, [], [], [new TeamCompetitionStanding(1, "Gestir", "GES", null, null, 5)]);

        // Act
        IRenderedComponent<MeetTeamStandings> cut = Render(standings, true);

        // Assert
        cut.FindAll("a").Count.ShouldBe(0);
        cut.Find("span.standings-name").TextContent.ShouldBe("Gestir");
    }

    [Fact]
    public void TiedRanks_ShowTheSameNumber()
    {
        // Arrange
        MeetTeamPointsResponse standings = new(
            false, [], [], [Make(5, "KA", 12), Make(5, "Breiðablik", 12)]);

        // Act
        IRenderedComponent<MeetTeamStandings> cut = Render(standings, true);

        // Assert
        cut.FindAll(".standings-rank").Select(r => r.TextContent).ShouldBe(["5", "5"]);
    }

    public void Dispose() => _context.Dispose();

    private static TeamCompetitionStanding Make(int rank, string name, int points) =>
        new(rank, name, name, "club-" + rank + "-" + points, null, points);

    private IRenderedComponent<MeetTeamStandings> Render(MeetTeamPointsResponse standings, bool preGenderSplit) =>
        _context.Render<MeetTeamStandings>(p => p
            .Add(c => c.Standings, standings)
            .Add(c => c.IsPreGenderSplit, preGenderSplit));
}
