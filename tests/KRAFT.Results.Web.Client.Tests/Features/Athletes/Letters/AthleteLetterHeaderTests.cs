using Bunit;

using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Web.Client.Features.Athletes.Components.Letters;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Athletes.Letters;

public sealed class AthleteLetterHeaderTests : IDisposable
{
    private static readonly IReadOnlyList<AthleteLetterCount> Letters = [new("A", 184), new("Á", 49), new("Þ", 64), new("Ö", 6)];

    private readonly BunitContext _context = new();

    [Fact]
    public void HeadingIsAButtonReadingKeppendurAndTheLetter()
    {
        // Act
        IRenderedComponent<AthleteLetterHeader> cut = Render("Þ", Letters);

        // Assert
        cut.Find("h1 > button[type='button']").TextContent.Trim().ShouldBe("Keppendur á Þ");
    }

    [Theory]
    [InlineData(false, "false")]
    [InlineData(true, "true")]
    public void HeadingButton_TellsWhetherTheBoardIsOpen(bool expanded, string ariaExpanded)
    {
        // Act
        IRenderedComponent<AthleteLetterHeader> cut = Render("Þ", Letters, expanded);

        // Assert
        cut.Find("h1 > button").GetAttribute("aria-expanded").ShouldBe(ariaExpanded);
    }

    [Fact]
    public void ClickingTheHeading_AsksToToggleTheBoard()
    {
        // Arrange
        int toggles = 0;
        IRenderedComponent<AthleteLetterHeader> cut = _context.Render<AthleteLetterHeader>(p => p
            .Add(c => c.Letter, "Þ")
            .Add(c => c.Letters, Letters)
            .Add(c => c.OnToggle, () => toggles++));

        // Act
        cut.Find("h1 > button").Click();

        // Assert
        toggles.ShouldBe(1);
    }

    [Fact]
    public void Arrows_StepToTheNeighbouringLetters()
    {
        // Act
        IRenderedComponent<AthleteLetterHeader> cut = Render("Á", Letters);

        // Assert
        cut.Find("a[aria-label='Fyrri stafur']").GetAttribute("href").ShouldBe("/athletes/letter/A");
        cut.Find("a[aria-label='Næsti stafur']").GetAttribute("href").ShouldBe("/athletes/letter/%C3%9E");
    }

    [Fact]
    public void PreviousArrow_IsDisabled_OnTheFirstLetter()
    {
        // Act
        IRenderedComponent<AthleteLetterHeader> cut = Render("A", Letters);

        // Assert
        cut.FindAll("a[aria-label='Fyrri stafur']").ShouldBeEmpty();
        cut.Find("span[aria-label='Fyrri stafur']").GetAttribute("aria-disabled").ShouldBe("true");
    }

    [Fact]
    public void NextArrow_IsDisabled_OnTheLastLetter()
    {
        // Act
        IRenderedComponent<AthleteLetterHeader> cut = Render("Ö", Letters);

        // Assert
        cut.FindAll("a[aria-label='Næsti stafur']").ShouldBeEmpty();
        cut.Find("span[aria-label='Næsti stafur']").GetAttribute("aria-disabled").ShouldBe("true");
    }

    [Fact]
    public void BothArrows_AreDisabled_WhenTheLetterIsNotListed()
    {
        // Act
        IRenderedComponent<AthleteLetterHeader> cut = Render("Q", Letters);

        // Assert
        cut.FindAll("a.athlete-letter-arrow").ShouldBeEmpty();
    }

    [Fact]
    public void BothArrows_AreDisabled_WhileTheLettersLoad()
    {
        // Act
        IRenderedComponent<AthleteLetterHeader> cut = Render("Á", null);

        // Assert
        cut.FindAll("a.athlete-letter-arrow").ShouldBeEmpty();
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    private IRenderedComponent<AthleteLetterHeader> Render(string letter, IReadOnlyList<AthleteLetterCount>? letters, bool expanded = false) =>
        _context.Render<AthleteLetterHeader>(p => p
            .Add(c => c.Letter, letter)
            .Add(c => c.Letters, letters)
            .Add(c => c.Expanded, expanded));
}
