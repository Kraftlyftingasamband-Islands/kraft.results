using Bunit;

using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Web.Client.Features.Athletes.Components.Letters;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Athletes.Letters;

public sealed class AthleteLetterBoardTests : IDisposable
{
    private readonly BunitContext _context = new();

    [Fact]
    public void HasOneSquarePerLetter_InTheGivenOrder()
    {
        // Act
        IRenderedComponent<AthleteLetterBoard> cut = Render([new("A", 184), new("Á", 49), new("Þ", 64), new("Ö", 6)]);

        // Assert
        cut.FindAll(".athlete-board-square").Select(x => x.FirstChild!.TextContent.Trim())
            .ShouldBe(["A", "Á", "Þ", "Ö"]);
    }

    [Fact]
    public void Square_LinksToTheLetterPage_ShowingLetterAndCount()
    {
        // Act
        IRenderedComponent<AthleteLetterBoard> cut = Render([new("Þ", 64)]);

        // Assert
        AngleSharp.Dom.IElement square = cut.Find(".athlete-board-square");
        square.ShouldSatisfyAllConditions(
            () => square.GetAttribute("href").ShouldBe("/athletes/letter/%C3%9E"),
            () => square.GetAttribute("aria-label").ShouldBe("Þ, 64 keppendur"),
            () => square.QuerySelector("small")!.TextContent.ShouldBe("64"));
    }

    [Fact]
    public void Square_NamesASingleAthleteInTheSingular()
    {
        // Act
        IRenderedComponent<AthleteLetterBoard> cut = Render([new("Ú", 1)]);

        // Assert
        cut.Find(".athlete-board-square").GetAttribute("aria-label").ShouldBe("Ú, 1 keppandi");
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(24, 1)]
    [InlineData(25, 2)]
    [InlineData(74, 2)]
    [InlineData(75, 3)]
    [InlineData(149, 3)]
    [InlineData(150, 4)]
    [InlineData(240, 4)]
    public void ShadesSquareByAthleteCount_InFourSteps(int athleteCount, int level)
    {
        // Act
        IRenderedComponent<AthleteLetterBoard> cut = Render([new("S", athleteCount)]);

        // Assert
        cut.Find(".athlete-board-square").ClassList.ShouldContain($"athlete-board-level-{level}");
    }

    [Fact]
    public void SelectedLetter_IsMarkedAsTheCurrentPage()
    {
        // Act
        IRenderedComponent<AthleteLetterBoard> cut = _context.Render<AthleteLetterBoard>(p => p
            .Add(c => c.Letters, [new("A", 3), new("B", 2)])
            .Add(c => c.SelectedLetter, "B"));

        // Assert
        cut.FindAll("[aria-current]").ShouldHaveSingleItem().GetAttribute("href").ShouldBe("/athletes/letter/B");
        cut.Find("a[href='/athletes/letter/B']").GetAttribute("aria-current").ShouldBe("page");
    }

    [Fact]
    public void WithoutSelectedLetter_NoSquareIsTheCurrentPage()
    {
        // Act
        IRenderedComponent<AthleteLetterBoard> cut = Render([new("A", 3), new("B", 2)]);

        // Assert
        cut.FindAll("[aria-current]").ShouldBeEmpty();
    }

    [Fact]
    public void WithoutLetters_RendersNothing()
    {
        // Act
        IRenderedComponent<AthleteLetterBoard> cut = Render([]);

        // Assert
        cut.Markup.Trim().ShouldBeEmpty();
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    private IRenderedComponent<AthleteLetterBoard> Render(IReadOnlyList<AthleteLetterCount> letters) =>
        _context.Render<AthleteLetterBoard>(p => p.Add(c => c.Letters, letters));
}
