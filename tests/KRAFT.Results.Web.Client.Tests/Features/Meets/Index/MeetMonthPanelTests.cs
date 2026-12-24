using Bunit;

using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Web.Client.Features.Meets.Components.Index;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Meets.Index;

public sealed class MeetMonthPanelTests : IDisposable
{
    private readonly BunitContext _context = new();

    [Fact]
    public void ShowsMonthHeading()
    {
        // Act
        IRenderedComponent<MeetMonthPanel> cut = Render("Febrúar", [MakeMeet("a")]);

        // Assert
        cut.Find("h2.meet-month-heading").TextContent.ShouldBe("Febrúar");
    }

    [Fact]
    public void ListsOneRowPerMeetInGivenOrder()
    {
        // Act
        IRenderedComponent<MeetMonthPanel> cut = Render("Febrúar", [MakeMeet("b"), MakeMeet("a"), MakeMeet("c")]);

        // Assert
        cut.FindAll("ul.meet-month-panel > li a.meet-row")
            .Select(x => x.GetAttribute("href"))
            .ShouldBe(["/meets/b", "/meets/a", "/meets/c"]);
    }

    [Fact]
    public void WhenHeadingLevelIsThree_ShowsMonthHeadingAsH3()
    {
        // Act
        IRenderedComponent<MeetMonthPanel> cut = _context.Render<MeetMonthPanel>(p => p
            .Add(c => c.Month, "Janúar 2027")
            .Add(c => c.Meets, [MakeMeet("a")])
            .Add(c => c.HeadingLevel, 3));

        // Assert
        cut.Find("h3.meet-month-heading").TextContent.ShouldBe("Janúar 2027");
        cut.FindAll("h2").ShouldBeEmpty();
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    private static MeetSummary MakeMeet(string slug) =>
        new(slug, slug, null, new DateOnly(2026, 2, 7), null, "Kraftlyftingar", "Kraftlyftingar", true, false, false, false, 5, MeetAgeGroups.None, false, false);

    private IRenderedComponent<MeetMonthPanel> Render(string month, IReadOnlyList<MeetSummary> meets) =>
        _context.Render<MeetMonthPanel>(p => p
            .Add(c => c.Month, month)
            .Add(c => c.Meets, meets));
}
