using AngleSharp.Dom;

using Bunit;

using KRAFT.Results.Contracts.Clubs;
using KRAFT.Results.Web.Client.Features.Clubs.Components.Timeline;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Clubs.Timeline;

public sealed class ClubSeasonTimelineTests : IDisposable
{
    private const string ScrollIdentifier = "Kraftresults.scrollTimeline";

    private readonly BunitContext _context = new();

    public ClubSeasonTimelineTests()
    {
        _context.JSInterop.SetupVoid(ScrollIdentifier, _ => true);
    }

    [Fact]
    public void IsLabelledAndTitled()
    {
        // Act
        IRenderedComponent<ClubSeasonTimeline> cut = Render(2024, Year(2024, 10), Year(2023, 5));

        // Assert
        cut.Find("section").GetAttribute("aria-label").ShouldBe("Velja tímabil");
        cut.Find(".season-timeline-title").TextContent.ShouldBe("Keppendur eftir árum");
    }

    [Fact]
    public void ShowsOneColumnPerYear_FromFirstToLatestYear()
    {
        // Act
        IRenderedComponent<ClubSeasonTimeline> cut = Render(2024, Year(2024, 10), Year(2021, 5));

        // Assert
        cut.FindAll(".season-timeline-label").Select(l => l.TextContent).ShouldBe(["2021", "2022", "2023", "2024"]);
    }

    [Fact]
    public void LinksEachYearWithResults_ToItsSeason()
    {
        // Act
        IRenderedComponent<ClubSeasonTimeline> cut = Render(2024, Year(2024, 10), Year(2023, 5));

        // Assert
        cut.FindAll("a.season-timeline-bar").Select(a => a.GetAttribute("href"))
            .ShouldBe(["/teams/thor/2023", "/teams/thor/2024"]);
    }

    [Theory]
    [InlineData(1, "2023, 1 keppandi")]
    [InlineData(11, "2023, 11 keppendur")]
    [InlineData(21, "2023, 21 keppandi")]
    [InlineData(54, "2023, 54 keppendur")]
    public void NamesEachBarByYearAndAthleteCount(int count, string expected)
    {
        // Act
        IRenderedComponent<ClubSeasonTimeline> cut = Render(2024, Year(2024, 10), Year(2023, count));

        // Assert
        cut.FindAll("a.season-timeline-bar")[0].GetAttribute("aria-label").ShouldBe(expected);
    }

    [Fact]
    public void ScalesBarHeight_ToLargestCount_WithTwoPixelMinimum()
    {
        // Act
        IRenderedComponent<ClubSeasonTimeline> cut = Render(2024, Year(2024, 54), Year(2023, 27), Year(2022, 1));

        // Assert
        cut.FindAll(".season-timeline-fill").Select(f => f.GetAttribute("style"))
            .ShouldBe(["height: 2px", "height: 36px", "height: 72px"]);
    }

    [Fact]
    public void HighlightsSelectedYear_WithCountAndCurrentPage()
    {
        // Act
        IRenderedComponent<ClubSeasonTimeline> cut = Render(2023, Year(2024, 10), Year(2023, 5));

        // Assert
        IElement selected = cut.Find("a[aria-current='page']");
        selected.GetAttribute("href").ShouldBe("/teams/thor/2023");
        selected.ClassList.ShouldContain("is-selected");
        selected.QuerySelector(".season-timeline-count").ShouldNotBeNull().TextContent.ShouldBe("5");
        cut.FindAll("[aria-current]").Count.ShouldBe(1);
        cut.FindAll(".is-selected").Count.ShouldBe(1);
    }

    [Fact]
    public void ShowsYearWithoutResults_AsUnlinkedGapWithoutCount()
    {
        // Act
        IRenderedComponent<ClubSeasonTimeline> cut = Render(2022, Year(2024, 10), Year(2021, 5));

        // Assert
        IReadOnlyList<IElement> gaps = cut.FindAll(".season-timeline-gap");
        gaps.Select(g => g.TextContent.Trim()).ShouldBe(["2022", "2023"]);
        gaps.ShouldAllBe(g => g.TagName != "A" && g.QuerySelector("a") == null && g.QuerySelector(".season-timeline-count") == null);
        cut.FindAll("[aria-current]").Count.ShouldBe(0);
    }

    [Fact]
    public void HighlightsNothing_WhenSelectedYearIsOutsideRange()
    {
        // Act
        IRenderedComponent<ClubSeasonTimeline> cut = Render(2019, Year(2024, 10), Year(2023, 5));

        // Assert
        cut.FindAll("[aria-current]").Count.ShouldBe(0);
        cut.FindAll(".is-selected").Count.ShouldBe(0);
    }

    [Fact]
    public void ScrollsSelectedYearIntoView_AfterFirstRender()
    {
        // Act
        Render(2024, Year(2024, 10), Year(2023, 5));

        // Assert
        _context.JSInterop.VerifyInvoke(ScrollIdentifier, calledTimes: 1);
    }

    [Fact]
    public void MarksWinningYearInGold_AndNamesTheWin()
    {
        // Act
        IRenderedComponent<ClubSeasonTimeline> cut = Render(2024, Year(2024, 10), WinningYear(2023, 21));

        // Assert
        IElement winner = cut.Find("a[href='/teams/thor/2023']");
        winner.GetAttribute("aria-label").ShouldBe("2023, 21 keppandi, sigur í liðakeppni");
        winner.QuerySelector(".season-timeline-win .season-timeline-star").ShouldNotBeNull();
        IElement other = cut.Find("a[href='/teams/thor/2024']");
        other.GetAttribute("aria-label").ShouldBe("2024, 10 keppendur");
        other.QuerySelector(".season-timeline-star").ShouldBeNull();
    }

    [Fact]
    public void ShowsWinLegend_WhenAYearWasWon()
    {
        // Act
        IRenderedComponent<ClubSeasonTimeline> cut = Render(2024, Year(2024, 10), WinningYear(2022, 5));

        // Assert
        cut.Find(".season-timeline-key").TextContent.ShouldBe("Sigur í liðakeppni");
        cut.Find(".season-timeline-gap").QuerySelector(".season-timeline-star").ShouldBeNull();
    }

    [Fact]
    public void HasNoWinLegendOrMarks_WhenNoYearWasWon()
    {
        // Act
        IRenderedComponent<ClubSeasonTimeline> cut = Render(2024, Year(2024, 10), Year(2023, 5));

        // Assert
        cut.FindAll(".season-timeline-key").Count.ShouldBe(0);
        cut.FindAll(".season-timeline-star").Count.ShouldBe(0);
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    private static ClubSeasonYear Year(int year, int athleteCount) => new(year, athleteCount, false);

    private static ClubSeasonYear WinningYear(int year, int athleteCount) => new(year, athleteCount, true);

    private IRenderedComponent<ClubSeasonTimeline> Render(int selectedYear, params ClubSeasonYear[] years) =>
        _context.Render<ClubSeasonTimeline>(p => p
            .Add(c => c.Slug, "thor")
            .Add(c => c.SelectedYear, selectedYear)
            .Add(c => c.Years, years));
}
