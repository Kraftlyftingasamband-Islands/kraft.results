using AngleSharp.Dom;

using Bunit;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Countries;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.Web.Client.Features.Meets;
using KRAFT.Results.Web.Client.Features.Users.MyAthlete;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Meets;

public sealed class MeetDetailsPageScheduleTests : IDisposable
{
    private static readonly DateOnly MeetDay = new(2027, 4, 24);
    private static readonly DateTime PublishedAt = new(2027, 4, 19, 10, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime UpdatedAt = new(2027, 4, 20, 14, 5, 0, DateTimeKind.Utc);

    private readonly BunitContext _context = new();

    [Fact]
    public void ScheduleReplacesTheRegisteredLifters_OnceItIsPublished()
    {
        // Arrange
        MeetSchedule schedule = Schedule(groups: [Group(1, 11, 0, "Allar konur", Lifter("Anna Jónsdóttir")), Group(2, 11, 45, "Karlar", Lifter("Jón Jónsson"))]);
        RegisterHttpClient(schedule, registeredLifters: [Lifter("Anna Jónsdóttir"), Lifter("Jón Jónsson")]);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.Find("h2#dagskra").TextContent.ShouldBe("Dagskrá"));
        cut.FindAll("h2#skradir").ShouldBeEmpty();
        cut.Find(".schedule-updated").TextContent.ShouldBe("Síðast uppfært 20.04.2027 kl. 14:05");
        cut.FindAll(".schedule-start-time").Select(t => t.TextContent).ShouldBe(["11:00", "11:45"]);
        cut.FindAll(".schedule-start-label").Select(t => t.TextContent).ShouldBe(["Keppni hefst", "Keppni hefst"]);
        cut.FindAll(".schedule-title").Select(t => t.TextContent.Trim()).ShouldBe(["Holl 1", "Holl 2"]);
        cut.FindAll(".schedule-description").Select(t => t.TextContent).ShouldBe(["Allar konur", "Karlar"]);
        cut.FindAll(".schedule-group")[0].QuerySelectorAll(".schedule-prep dt").Select(t => t.TextContent).ShouldBe(["Vigtun"]);
        cut.FindAll(".schedule-group")[0].QuerySelectorAll(".schedule-prep dd").Select(t => t.TextContent).ShouldBe(["09:00–10:30"]);
        cut.FindAll(".schedule-lifters summary").Select(s => s.TextContent).ShouldBe(["1 keppandi", "1 keppandi"]);
        cut.FindAll(".schedule-lifters .registration-name").Select(n => n.TextContent).ShouldBe(["Anna Jónsdóttir", "Jón Jónsson"]);
        cut.FindAll(".section-nav-link").ShouldHaveSingleItem().GetAttribute("href").ShouldBe("/meets/test-meet#dagskra");
        cut.FindAll(".meet-header-tags .meet-tag").ShouldContain(t => t.TextContent == "2 skráðir");
    }

    [Fact]
    public void ListsLiftersWithoutAGroupUnderAnHolls()
    {
        // Arrange
        MeetSchedule schedule = Schedule(groups: [Group(1, 11, 0, "Allar", Lifter("Anna Jónsdóttir"))], ungrouped: [Lifter("Seinn Sigurðsson")]);
        RegisterHttpClient(schedule, registeredLifters: [Lifter("Anna Jónsdóttir"), Lifter("Seinn Sigurðsson")]);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".schedule-ungrouped").TextContent.ShouldBe("Án holls"));
        cut.FindAll(".schedule > .registrations .registration-name").Select(n => n.TextContent).ShouldBe(["Seinn Sigurðsson"]);
    }

    [Fact]
    public void NeverShowsAnUnpublishedSchedule()
    {
        // Arrange
        MeetSchedule schedule = Schedule(groups: [Group(1, 11, 0, "Allar", Lifter("Anna Jónsdóttir"))]) with { PublishedAt = null };
        RegisterHttpClient(schedule, registeredLifters: [Lifter("Anna Jónsdóttir")]);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.Find("h2#skradir").TextContent.ShouldBe("Skráðir keppendur"));
        cut.FindAll("#dagskra").ShouldBeEmpty();
        cut.Find(".meet-header-where").TextContent.ShouldBe("24.04.2027, Reykjavík");
    }

    [Fact]
    public void ShowsTheRegisteredLifters_WithoutASchedule()
    {
        // Arrange
        RegisterHttpClient(schedule: null, registeredLifters: [Lifter("Anna Jónsdóttir")]);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.Find("h2#skradir").TextContent.ShouldBe("Skráðir keppendur"));
        cut.FindAll("#dagskra").ShouldBeEmpty();
        cut.FindAll(".section-nav-link").ShouldHaveSingleItem().GetAttribute("href").ShouldBe("/meets/test-meet#skradir");
    }

    [Fact]
    public void ScheduleReplacesTheMeetDateMessage_OfAnUpcomingMeet()
    {
        // Arrange
        MeetSchedule schedule = Schedule(groups: [Group(1, 11, 0, "Allar", Lifter("Anna Jónsdóttir"))]);
        RegisterHttpClient(schedule, registeredLifters: [], showsRegistrations: false);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.Find("h2#dagskra").TextContent.ShouldBe("Dagskrá"));
        cut.FindAll(".meet-message").ShouldBeEmpty();
    }

    [Fact]
    public void NamesThePlatform_OnlyWhenTheMeetHasMoreThanOne()
    {
        // Arrange
        MeetSchedule schedule = Schedule(platformCount: 2, groups: [Group(1, 11, 0, "Konur", Lifter("Anna Jónsdóttir")), Group(2, 11, 0, "Karlar", Lifter("Jón Jónsson")) with { PlatformNumber = 2 }]);
        RegisterHttpClient(schedule, registeredLifters: [Lifter("Anna Jónsdóttir"), Lifter("Jón Jónsson")]);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".schedule-platform").Select(p => p.TextContent).ShouldBe(["Pallur 1", "Pallur 2"]));
    }

    [Fact]
    public void LeavesOutThePlatform_WhenTheMeetHasOne()
    {
        // Arrange
        MeetSchedule schedule = Schedule(groups: [Group(1, 11, 0, "Allar", Lifter("Anna Jónsdóttir"))]);
        RegisterHttpClient(schedule, registeredLifters: [Lifter("Anna Jónsdóttir")]);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.Find("h2#dagskra").ShouldNotBeNull());
        cut.FindAll(".schedule-platform").ShouldBeEmpty();
    }

    [Fact]
    public void HeadsEachPartOfTheDay_WhenTheDayIsSplit()
    {
        // Arrange
        MeetSchedule schedule = Schedule(groups:
        [
            Group(1, 10, 0, "Konur", Lifter("Anna Jónsdóttir")),
            Group(2, 15, 0, "Karlar", Lifter("Jón Jónsson")) with { DayPart = DayPart.Second },
        ]);
        RegisterHttpClient(schedule, registeredLifters: [Lifter("Anna Jónsdóttir"), Lifter("Jón Jónsson")]);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".schedule-part").Select(h => h.TextContent).ShouldBe(["Fyrri hluti", "Seinni hluti"]));
        cut.FindAll(".schedule-card").Select(c => c.QuerySelectorAll(".schedule-group").Length).ShouldBe([1, 1]);
    }

    [Fact]
    public void SaysOnceUnderTheLastUpdatedLine_ThatTheEquipmentIsCheckedBeforeOrDuringTheWeighIn()
    {
        // Arrange
        MeetSchedule schedule = Schedule(groups: [Group(1, 10, 0, "Konur", Lifter("Anna Jónsdóttir")), Group(2, 11, 0, "Karlar", Lifter("Jón Jónsson"))]);
        RegisterHttpClient(schedule, registeredLifters: [Lifter("Anna Jónsdóttir"), Lifter("Jón Jónsson")]);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.Find("h2#dagskra").ShouldNotBeNull());
        IElement sentence = cut.FindAll(".schedule-equipment-check").ShouldHaveSingleItem();
        sentence.TextContent.ShouldBe("Búnaðarskoðun fyrir eða á meðan á vigtun stendur");
        sentence.PreviousElementSibling!.ClassList.ShouldContain("schedule-updated");
        sentence.NextElementSibling!.ClassList.ShouldContain("schedule-card");
        cut.FindAll(".schedule-prep dt").ShouldAllBe(t => t.TextContent == "Vigtun");
    }

    [Fact]
    public void SaysOnceAboveTheFirstPart_ThatTheEquipmentIsCheckedBeforeOrDuringTheWeighIn_WhenTheDayIsSplit()
    {
        // Arrange
        MeetSchedule schedule = Schedule(groups:
        [
            Group(1, 10, 0, "Konur", Lifter("Anna Jónsdóttir")),
            Group(2, 15, 0, "Karlar", Lifter("Jón Jónsson")) with { DayPart = DayPart.Second },
        ]);
        RegisterHttpClient(schedule, registeredLifters: [Lifter("Anna Jónsdóttir"), Lifter("Jón Jónsson")]);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".schedule-part").Count.ShouldBe(2));
        IElement sentence = cut.FindAll(".schedule-equipment-check").ShouldHaveSingleItem();
        sentence.TextContent.ShouldBe("Búnaðarskoðun fyrir eða á meðan á vigtun stendur");
        sentence.NextElementSibling!.TextContent.ShouldBe("Fyrri hluti");
    }

    [Fact]
    public void HasNoPartHeadings_WhenTheDayIsNotSplit()
    {
        // Arrange
        MeetSchedule schedule = Schedule(groups: [Group(1, 10, 0, "Konur", Lifter("Anna Jónsdóttir")), Group(2, 11, 0, "Karlar", Lifter("Jón Jónsson"))]);
        RegisterHttpClient(schedule, registeredLifters: [Lifter("Anna Jónsdóttir"), Lifter("Jón Jónsson")]);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.Find("h2#dagskra").ShouldNotBeNull());
        cut.FindAll(".schedule-part").ShouldBeEmpty();
    }

    [Fact]
    public void WhereLine_GivesTheFirstStart_OfAOneDayMeet()
    {
        // Arrange
        MeetSchedule schedule = Schedule(groups: [Group(2, 11, 45, "Karlar", Lifter("Jón Jónsson")), Group(1, 11, 0, "Konur", Lifter("Anna Jónsdóttir"))]);
        RegisterHttpClient(schedule, registeredLifters: [Lifter("Anna Jónsdóttir"), Lifter("Jón Jónsson")]);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".meet-header-where").TextContent.ShouldBe("24.04.2027 kl. 11:00, Reykjavík"));
    }

    [Fact]
    public void WhereLine_GivesTheFirstStartAndTheEndDate_OfAMultiDayMeet()
    {
        // Arrange
        MeetSchedule schedule = Schedule(groups: [Group(1, 9, 30, "Konur", Lifter("Anna Jónsdóttir"))]);
        RegisterHttpClient(schedule, registeredLifters: [Lifter("Anna Jónsdóttir")], endDate: MeetDay.AddDays(1));

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".meet-header-where").TextContent.ShouldBe("24.04.2027 kl. 09:30 - 25.04.2027, Reykjavík"));
    }

    [Fact]
    public void ShowsTheScheduleBelowTheResults_AfterTheMeet()
    {
        // Arrange
        MeetSchedule schedule = Schedule(groups: [Group(1, 11, 0, "Allar", Lifter("Anna Jónsdóttir"))]);
        MeetParticipation participation = new(
            ParticipationId: 1,
            MeetId: 1,
            Rank: 1,
            Athlete: "Anna Jónsdóttir",
            AthleteSlug: "anna-jonsdottir",
            Gender: "Konur",
            YearOfBirth: 1995,
            AgeCategory: "Opinn flokkur",
            AgeCategorySlug: "open",
            WeightCategory: "63",
            Club: "Stjarnan",
            ClubSlug: "stjarnan",
            ClubLogoImageFilename: null,
            Country: new ParticipationCountry("ISL", "IS", "Ísland"),
            BodyWeight: 62m,
            Total: 400m,
            IpfPoints: 0m,
            Disqualified: false,
            Attempts: [new MeetAttempt(Discipline.Squat, 1, 150m, true)]);
        RegisterHttpClient(schedule, registeredLifters: null, participations: [participation], isUpcoming: false, showsRegistrations: false, startDate: new DateOnly(2026, 4, 24));

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll("h2:not(.confirm-dialog-title)").Select(h => h.Id).ShouldBe(["urslit", "dagskra"]));
        cut.FindAll(".section-nav-link").Select(l => l.TextContent.Trim()).ShouldBe(["Úrslit", "Dagskrá"]);
    }

    public void Dispose() => _context.Dispose();

    private static MeetRegisteredLifter Lifter(string name) =>
        new(name, name.ToLowerInvariant().Replace(' ', '-'), "Konur", 1995, "Opinn flokkur", "open", "63", 63m, "Stjarnan", null, new ParticipationCountry("ISL", "IS", "Ísland"), null);

    private static DateTime At(int hour, int minute) => MeetDay.ToDateTime(new TimeOnly(hour, minute));

    private static MeetScheduleGroup Group(int number, int hour, int minute, string description, params MeetRegisteredLifter[] lifters) =>
        new(number, 1, DayPart.First, description, new GroupTimes(At(hour, minute), At(9, 0), At(10, 30)), lifters);

    private static MeetSchedule Schedule(IReadOnlyList<MeetScheduleGroup> groups, IReadOnlyList<MeetRegisteredLifter>? ungrouped = null, int platformCount = 1) =>
        new(PublishedAt, UpdatedAt, platformCount, groups, ungrouped ?? []);

    private IRenderedComponent<MeetDetailsPage> RenderPage() =>
        _context.Render<MeetDetailsPage>(parameters => parameters.Add(p => p.Slug, "test-meet"));

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void RegisterHttpClient(
        MeetSchedule? schedule,
        List<MeetRegisteredLifter>? registeredLifters,
        List<MeetParticipation>? participations = null,
        bool isUpcoming = true,
        bool showsRegistrations = true,
        DateOnly? startDate = null,
        DateOnly? endDate = null)
    {
        MeetDetailsPageMockHandler handler = new(
            participations ?? [],
            startDate: startDate ?? MeetDay,
            endDate: endDate,
            isUpcoming: isUpcoming,
            showsRegistrations: showsRegistrations,
            registeredLifters: registeredLifters,
            schedule: schedule);

        _context.Services.AddSingleton(new HttpClient(handler) { BaseAddress = new Uri("http://localhost") });
        _context.Services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        _context.Services.AddScoped<MyAthleteState>();
        _context.Services.AddSingleton<TimeProvider>(TimeProvider.System);
        _context.Services.AddSingleton(new LiveMeetFeed(new HttpClient(new FailingHttpMessageHandler()) { BaseAddress = new Uri("http://localhost") }, TimeProvider.System));
        _context.AddAuthorization();
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
    }
}
