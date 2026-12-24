using Bunit;

using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Web.Client.Features.Meets.Components.Index;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Meets.Index;

public sealed class MeetYearListTests : IDisposable
{
    private static readonly DateOnly Today = new(2026, 12, 21);

    private readonly BunitContext _context = new();

    [Fact]
    public void GroupsMeetsUnderMonthHeadings()
    {
        // Act
        IRenderedComponent<MeetYearList> cut = Render([Finished("a", 1, 18), Finished("b", 2, 1)], today: null);

        // Assert
        cut.FindAll(".meet-month-heading").Select(x => x.TextContent).ShouldBe(["Janúar", "Febrúar"]);
    }

    [Fact]
    public void WithoutToday_ShowsNoTodayLine()
    {
        // Act
        IRenderedComponent<MeetYearList> cut = Render([Finished("a", 1, 18), Upcoming("b", 2, 1)], today: null);

        // Assert
        cut.FindAll(".meet-today").ShouldBeEmpty();
    }

    [Fact]
    public void TodayLine_ReadsTheDayAndMonth()
    {
        // Act
        IRenderedComponent<MeetYearList> cut = Render([Finished("a", 1, 18)], Today);

        // Assert
        cut.Find(".meet-today").TextContent.Trim().ShouldBe("Í dag, 21. desember");
    }

    [Fact]
    public void TodayLine_SitsBetweenTheLastFinishedAndTheFirstUpcomingMeet()
    {
        // Act
        IRenderedComponent<MeetYearList> cut = Render([Finished("a", 1, 18), Upcoming("b", 2, 1)], Today);

        // Assert
        Sequence(cut).ShouldBe(["/meets/a", "today", "/meets/b"]);
    }

    [Fact]
    public void TodayLine_ComesBeforeAnOngoingMeet()
    {
        // Act
        IRenderedComponent<MeetYearList> cut = Render([Finished("a", 1, 18), Ongoing("b", 2, 1), Upcoming("c", 3, 1)], Today);

        // Assert
        Sequence(cut).ShouldBe(["/meets/a", "today", "/meets/b", "/meets/c"]);
    }

    [Fact]
    public void WhenAllMeetsAreFinished_TodayLineComesLast()
    {
        // Act
        IRenderedComponent<MeetYearList> cut = Render([Finished("a", 1, 18), Finished("b", 11, 29)], Today);

        // Assert
        Sequence(cut).ShouldBe(["/meets/a", "/meets/b", "today"]);
    }

    [Fact]
    public void WhenNoMeetIsFinished_TodayLineComesFirst()
    {
        // Act
        IRenderedComponent<MeetYearList> cut = Render([Upcoming("a", 1, 18), Upcoming("b", 2, 1)], Today);

        // Assert
        Sequence(cut).ShouldBe(["today", "/meets/a", "/meets/b"]);
    }

    [Fact]
    public void WhenTodayFallsInsideAMonth_SplitsItsPanel_WithOneHeading()
    {
        // Act
        IRenderedComponent<MeetYearList> cut = Render(
            [Finished("a", 12, 5), Upcoming("b", 12, 27), Upcoming("c", 12, 28)], Today);

        // Assert
        Sequence(cut).ShouldBe(["/meets/a", "today", "/meets/b", "/meets/c"]);
        cut.FindAll("ul.meet-month-panel").Count.ShouldBe(2);
        cut.FindAll(".meet-month-heading").Select(x => x.TextContent).ShouldBe(["Desember"]);
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    private static MeetSummary Finished(string slug, int month, int day) => Meet(slug, month, day, isUpcoming: false, isOngoing: false);

    private static MeetSummary Upcoming(string slug, int month, int day) => Meet(slug, month, day, isUpcoming: true, isOngoing: false);

    private static MeetSummary Ongoing(string slug, int month, int day) => Meet(slug, month, day, isUpcoming: false, isOngoing: true);

    private static MeetSummary Meet(string slug, int month, int day, bool isUpcoming, bool isOngoing) =>
        new(slug, slug, "Reykjavík", new DateOnly(2026, month, day), null, "Kraftlyftingar", "Kraftlyftingar", false, false, isUpcoming, isOngoing, 0, MeetAgeGroups.None, false, false);

    // Meet links and the today line in document order.
    private static List<string> Sequence(IRenderedComponent<MeetYearList> cut) =>
        cut.FindAll("a.meet-row, .meet-today")
            .Select(x => x.ClassList.Contains("meet-today") ? "today" : x.GetAttribute("href")!)
            .ToList();

    private IRenderedComponent<MeetYearList> Render(IReadOnlyList<MeetSummary> meets, DateOnly? today) =>
        _context.Render<MeetYearList>(p => p
            .Add(c => c.Meets, meets)
            .Add(c => c.Today, today));
}
