using Bunit;

using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Web.Client.Features.Meets.Components.Index;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Meets.Index;

public sealed class MeetYearHeaderTests : IDisposable
{
    private static readonly IReadOnlyList<MeetYearCount> Years = [new(2020, 23), new(2022, 32), new(2024, 32)];

    private readonly BunitContext _context = new();

    [Fact]
    public void HeadingIsAButtonReadingMotAndTheYear()
    {
        // Act
        IRenderedComponent<MeetYearHeader> cut = Render(2022, Years);

        // Assert
        cut.Find("h1 > button[type='button']").TextContent.Trim().ShouldBe("Mót 2022");
    }

    [Theory]
    [InlineData(false, "false")]
    [InlineData(true, "true")]
    public void HeadingButton_TellsWhetherTheBoardIsOpen(bool expanded, string ariaExpanded)
    {
        // Act
        IRenderedComponent<MeetYearHeader> cut = Render(2022, Years, expanded);

        // Assert
        cut.Find("h1 > button").GetAttribute("aria-expanded").ShouldBe(ariaExpanded);
    }

    [Fact]
    public void ClickingTheHeading_AsksToToggleTheBoard()
    {
        // Arrange
        int toggles = 0;
        IRenderedComponent<MeetYearHeader> cut = _context.Render<MeetYearHeader>(p => p
            .Add(c => c.Year, 2022)
            .Add(c => c.Years, Years)
            .Add(c => c.OnToggle, () => toggles++));

        // Act
        cut.Find("h1 > button").Click();

        // Assert
        toggles.ShouldBe(1);
    }

    [Fact]
    public void Arrows_SkipYearsWithoutMeets()
    {
        // Act
        IRenderedComponent<MeetYearHeader> cut = Render(2022, Years);

        // Assert
        cut.Find("a[aria-label='Fyrra ár']").GetAttribute("href").ShouldBe("/meets/2020");
        cut.Find("a[aria-label='Næsta ár']").GetAttribute("href").ShouldBe("/meets/2024");
    }

    [Fact]
    public void AtTheFirstYear_PreviousIsDisabled()
    {
        // Act
        IRenderedComponent<MeetYearHeader> cut = Render(2020, Years);

        // Assert
        cut.Find("[aria-label='Fyrra ár']").ShouldSatisfyAllConditions(
            x => x.TagName.ShouldBe("SPAN"),
            x => x.GetAttribute("aria-disabled").ShouldBe("true"));
        cut.Find("a[aria-label='Næsta ár']").GetAttribute("href").ShouldBe("/meets/2022");
    }

    [Fact]
    public void AtTheLastYear_NextIsDisabled()
    {
        // Act
        IRenderedComponent<MeetYearHeader> cut = Render(2024, Years);

        // Assert
        cut.Find("[aria-label='Næsta ár']").ShouldSatisfyAllConditions(
            x => x.TagName.ShouldBe("SPAN"),
            x => x.GetAttribute("aria-disabled").ShouldBe("true"));
        cut.Find("a[aria-label='Fyrra ár']").GetAttribute("href").ShouldBe("/meets/2022");
    }

    [Fact]
    public void AfterTheRange_PreviousLeadsBackToTheLastYear()
    {
        // Act
        IRenderedComponent<MeetYearHeader> cut = Render(2031, Years);

        // Assert
        cut.Find("a[aria-label='Fyrra ár']").GetAttribute("href").ShouldBe("/meets/2024");
        cut.Find("[aria-label='Næsta ár']").GetAttribute("aria-disabled").ShouldBe("true");
    }

    [Fact]
    public void BeforeTheRange_NextLeadsToTheFirstYear()
    {
        // Act
        IRenderedComponent<MeetYearHeader> cut = Render(1960, Years);

        // Assert
        cut.Find("a[aria-label='Næsta ár']").GetAttribute("href").ShouldBe("/meets/2020");
        cut.Find("[aria-label='Fyrra ár']").GetAttribute("aria-disabled").ShouldBe("true");
    }

    [Fact]
    public void WhileYearsAreUnknown_BothArrowsAreDisabled()
    {
        // Act
        IRenderedComponent<MeetYearHeader> cut = Render(2022, null);

        // Assert
        cut.FindAll("a").ShouldBeEmpty();
        cut.FindAll("[aria-disabled='true']").Count.ShouldBe(2);
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    private IRenderedComponent<MeetYearHeader> Render(int year, IReadOnlyList<MeetYearCount>? years, bool expanded = false) =>
        _context.Render<MeetYearHeader>(p => p
            .Add(c => c.Year, year)
            .Add(c => c.Years, years)
            .Add(c => c.Expanded, expanded));
}
