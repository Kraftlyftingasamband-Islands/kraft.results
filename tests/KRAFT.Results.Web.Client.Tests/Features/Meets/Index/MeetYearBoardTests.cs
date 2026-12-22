using Bunit;

using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Web.Client.Features.Meets.Components.Index;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Meets.Index;

public sealed class MeetYearBoardTests : IDisposable
{
    private readonly BunitContext _context = new();

    [Fact]
    public void HasOneRowPerDecade_FromTheFirstYearsDecadeToTheLastYears()
    {
        // Act
        IRenderedComponent<MeetYearBoard> cut = Render([new(1971, 1), new(1985, 24), new(2027, 26)]);

        // Assert
        cut.FindAll(".meet-board-decade").Select(x => x.TextContent)
            .ShouldBe(["1970", "1980", "1990", "2000", "2010", "2020"]);
    }

    [Fact]
    public void EachRow_HasTenYearCells()
    {
        // Act
        IRenderedComponent<MeetYearBoard> cut = Render([new(1971, 1), new(1985, 24)]);

        // Assert
        cut.FindAll(".meet-board-row").ShouldAllBe(row => row.QuerySelectorAll(".meet-board-cell").Length == 10);
    }

    [Fact]
    public void YearWithMeets_LinksToItsYearPage_NamedByYearAndCount()
    {
        // Act
        IRenderedComponent<MeetYearBoard> cut = Render([new(1971, 1), new(2026, 38)]);

        // Assert
        AngleSharp.Dom.IElement square = cut.Find("a[href='/meets/2026']");
        square.ShouldSatisfyAllConditions(
            () => square.GetAttribute("aria-label").ShouldBe("2026, 38 mót"),
            () => square.GetAttribute("title").ShouldBe("2026, 38 mót"),
            () => square.TextContent.ShouldBe("26"));
    }

    [Fact]
    public void YearsWithoutMeets_AreEmptyUnlinkedCells()
    {
        // Act
        IRenderedComponent<MeetYearBoard> cut = Render([new(1971, 1), new(1975, 2)]);

        // Assert
        AngleSharp.Dom.IElement row = cut.Find(".meet-board-row");
        row.QuerySelectorAll("a").Select(x => x.GetAttribute("href")).ShouldBe(["/meets/1971", "/meets/1975"]);
        row.QuerySelectorAll(".meet-board-cell").Where(x => x.TagName != "A")
            .ShouldAllBe(x => x.TextContent.Length == 0);
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(9, 1)]
    [InlineData(10, 2)]
    [InlineData(19, 2)]
    [InlineData(20, 3)]
    [InlineData(29, 3)]
    [InlineData(30, 4)]
    [InlineData(38, 4)]
    public void ShadesSquareByMeetCount_InFourSteps(int meetCount, int level)
    {
        // Act
        IRenderedComponent<MeetYearBoard> cut = Render([new(2000, meetCount)]);

        // Assert
        cut.Find("a[href='/meets/2000']").ClassList.ShouldContain($"meet-board-level-{level}");
    }

    [Fact]
    public void ShowsLegendOfTheFourSteps()
    {
        // Act
        IRenderedComponent<MeetYearBoard> cut = Render([new(2000, 1)]);

        // Assert
        AngleSharp.Dom.IElement legend = cut.Find(".meet-board-legend");
        legend.TextContent.Trim().ShouldStartWith("Fjöldi móta:");
        legend.QuerySelectorAll(".meet-board-legend-step").Select(x => x.TextContent.Trim())
            .ShouldBe(["1–9", "10–19", "20–29", "30 eða fleiri"]);
    }

    [Fact]
    public void SelectedYear_IsMarkedAsTheCurrentPage()
    {
        // Act
        IRenderedComponent<MeetYearBoard> cut = _context.Render<MeetYearBoard>(p => p
            .Add(c => c.Years, [new(2025, 38), new(2026, 38)])
            .Add(c => c.SelectedYear, 2026));

        // Assert
        cut.FindAll("[aria-current]").ShouldHaveSingleItem().GetAttribute("href").ShouldBe("/meets/2026");
        cut.Find("a[href='/meets/2026']").GetAttribute("aria-current").ShouldBe("page");
    }

    [Fact]
    public void WithoutSelectedYear_NoSquareIsTheCurrentPage()
    {
        // Act
        IRenderedComponent<MeetYearBoard> cut = Render([new(2025, 38), new(2026, 38)]);

        // Assert
        cut.FindAll("[aria-current]").ShouldBeEmpty();
    }

    [Fact]
    public void WithoutYears_RendersNothing()
    {
        // Act
        IRenderedComponent<MeetYearBoard> cut = Render([]);

        // Assert
        cut.Markup.Trim().ShouldBeEmpty();
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    private IRenderedComponent<MeetYearBoard> Render(IReadOnlyList<MeetYearCount> years) =>
        _context.Render<MeetYearBoard>(p => p.Add(c => c.Years, years));
}
