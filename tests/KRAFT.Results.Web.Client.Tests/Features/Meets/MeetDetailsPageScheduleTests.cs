using AngleSharp.Dom;

using Bunit;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Countries;
using KRAFT.Results.Contracts.Meets;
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
        MeetSchedule schedule = Schedule([Session(1, 9, Group(1, "Allar konur", Lifter("Anna Jónsdóttir")), Group(2, "Karlar", Lifter("Jón Jónsson")))]);
        RegisterHttpClient(schedule, registeredLifters: [Lifter("Anna Jónsdóttir"), Lifter("Jón Jónsson")]);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.Find("h2#dagskra").TextContent.ShouldBe("Dagskrá"));
        cut.FindAll("h2#skradir").ShouldBeEmpty();
        cut.Find(".schedule-updated").TextContent.ShouldBe("Síðast uppfært 20.04.2027 kl. 14:05");
        cut.FindAll(".schedule-start-time").Select(t => t.TextContent).ShouldBe(["11:00"]);
        cut.FindAll(".schedule-start-label").Select(t => t.TextContent).ShouldBe(["Keppni hefst"]);
        cut.FindAll(".schedule-title").Select(t => t.TextContent.Trim()).ShouldBe(["Holl 1", "Holl 2"]);
        cut.FindAll(".schedule-description").Select(t => t.TextContent).ShouldBe(["Allar konur", "Karlar"]);
        cut.FindAll(".schedule-prep dt").Select(t => t.TextContent).ShouldBe(["Vigtun", "Áætluð lok"]);
        cut.FindAll(".schedule-prep dd").Select(t => t.TextContent).ShouldBe(["09:00–10:30", "um 14:00"]);
        cut.FindAll(".schedule-group")[0].QuerySelectorAll(".schedule-after").ShouldBeEmpty();
        cut.FindAll(".schedule-group")[1].QuerySelector(".schedule-after")!.TextContent.ShouldBe("Lyftir á eftir holli 1");
        cut.FindAll(".schedule-lifters summary").Select(s => s.TextContent).ShouldBe(["1 keppandi", "1 keppandi"]);
        cut.FindAll(".schedule-lifters .registration-name").Select(n => n.TextContent).ShouldBe(["Anna Jónsdóttir", "Jón Jónsson"]);
        cut.FindAll(".section-nav-link").ShouldHaveSingleItem().GetAttribute("href").ShouldBe("/meets/test-meet#dagskra");
        cut.FindAll(".meet-header-tags .meet-tag").ShouldContain(t => t.TextContent == "2 skráðir");
    }

    [Fact]
    public void ListsLiftersWithoutAGroupUnderAnHolls()
    {
        // Arrange
        MeetSchedule schedule = Schedule([Session(1, 9, Group(1, "Allar", Lifter("Anna Jónsdóttir")))], ungrouped: [Lifter("Seinn Sigurðsson")]);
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
        MeetSchedule schedule = Schedule([Session(1, 9, Group(1, "Allar", Lifter("Anna Jónsdóttir")))]) with { PublishedAt = null };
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
        MeetSchedule schedule = Schedule([Session(1, 9, Group(1, "Allar", Lifter("Anna Jónsdóttir")))]);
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
        MeetSchedule schedule = Schedule([Session(1, 9, Group(1, "Konur", Lifter("Anna Jónsdóttir")), Group(2, "Karlar", Lifter("Jón Jónsson")) with { PlatformNumber = 2 })], platformCount: 2);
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
        MeetSchedule schedule = Schedule([Session(1, 9, Group(1, "Allar", Lifter("Anna Jónsdóttir")))]);
        RegisterHttpClient(schedule, registeredLifters: [Lifter("Anna Jónsdóttir")]);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.Find("h2#dagskra").ShouldNotBeNull());
        cut.FindAll(".schedule-platform").ShouldBeEmpty();
    }

    [Fact]
    public void HeadsEachSession_WhenTheMeetHasMoreThanOne()
    {
        // Arrange
        MeetSchedule schedule = Schedule([Session(1, 9, Group(1, "Konur", Lifter("Anna Jónsdóttir"))), Session(2, 14, Group(2, "Karlar", Lifter("Jón Jónsson")))]);
        RegisterHttpClient(schedule, registeredLifters: [Lifter("Anna Jónsdóttir"), Lifter("Jón Jónsson")]);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".schedule-session").Select(h => h.TextContent).ShouldBe(["Mótshluti 1", "Mótshluti 2"]));
        cut.FindAll(".schedule-card").Select(c => c.QuerySelectorAll(".schedule-group").Length).ShouldBe([1, 1]);
        cut.FindAll(".schedule-start-time").Select(t => t.TextContent).ShouldBe(["11:00", "16:00"]);
    }

    [Fact]
    public void NamesTheDayInEachHeading_WhenTheMeetLastsMoreThanOneDay()
    {
        // Arrange
        MeetSchedule schedule = Schedule([Session(1, 9, Group(1, "Konur", Lifter("Anna Jónsdóttir"))), Session(2, 9, Group(2, "Karlar", Lifter("Jón Jónsson"))) with { Day = MeetDay.AddDays(1) }])
            with { Days = [MeetDay, MeetDay.AddDays(1)] };
        RegisterHttpClient(schedule, registeredLifters: [Lifter("Anna Jónsdóttir"), Lifter("Jón Jónsson")], endDate: MeetDay.AddDays(1));

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".schedule-session").Select(h => h.TextContent).ShouldBe(["Mótshluti 1, lau. 24.04.2027", "Mótshluti 2, sun. 25.04.2027"]));
    }

    [Fact]
    public void LeavesOutTheTimes_OfASessionWithoutAWeighInStart()
    {
        // Arrange
        MeetScheduleSession untimed = Session(2, 14, Group(2, "Karlar", Lifter("Jón Jónsson"))) with { WeighInFrom = null, WeighInTo = null, StartsAt = null, ExpectedEnd = null };
        RegisterHttpClient(Schedule([Session(1, 9, Group(1, "Konur", Lifter("Anna Jónsdóttir"))), untimed]), registeredLifters: [Lifter("Anna Jónsdóttir"), Lifter("Jón Jónsson")]);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".schedule-session").Count.ShouldBe(2));
        IElement card = cut.FindAll(".schedule-card")[1];
        card.QuerySelector(".schedule-title")!.TextContent.Trim().ShouldBe("Holl 2");
        card.TextContent.ShouldNotContain("Keppni hefst");
        card.TextContent.ShouldNotContain("Vigtun");
    }

    [Fact]
    public void SaysOnceUnderTheLastUpdatedLine_ThatTheEquipmentIsCheckedBeforeOrDuringTheWeighIn()
    {
        // Arrange
        MeetSchedule schedule = Schedule([Session(1, 9, Group(1, "Konur", Lifter("Anna Jónsdóttir")), Group(2, "Karlar", Lifter("Jón Jónsson")))]);
        RegisterHttpClient(schedule, registeredLifters: [Lifter("Anna Jónsdóttir"), Lifter("Jón Jónsson")]);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.Find("h2#dagskra").ShouldNotBeNull());
        IElement sentence = cut.FindAll(".schedule-equipment-check").ShouldHaveSingleItem();
        sentence.TextContent.ShouldBe("Búnaðarskoðun fyrir eða á meðan á vigtun stendur");
        sentence.PreviousElementSibling!.ClassList.ShouldContain("schedule-updated");
        sentence.NextElementSibling!.ClassList.ShouldContain("schedule-card");
        cut.FindAll(".schedule-prep dt").Select(t => t.TextContent).ShouldBe(["Vigtun", "Áætluð lok"]);
    }

    [Fact]
    public void SaysOnceAboveTheFirstSession_ThatTheEquipmentIsCheckedBeforeOrDuringTheWeighIn()
    {
        // Arrange
        MeetSchedule schedule = Schedule([Session(1, 9, Group(1, "Konur", Lifter("Anna Jónsdóttir"))), Session(2, 14, Group(2, "Karlar", Lifter("Jón Jónsson")))]);
        RegisterHttpClient(schedule, registeredLifters: [Lifter("Anna Jónsdóttir"), Lifter("Jón Jónsson")]);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".schedule-session").Count.ShouldBe(2));
        IElement sentence = cut.FindAll(".schedule-equipment-check").ShouldHaveSingleItem();
        sentence.TextContent.ShouldBe("Búnaðarskoðun fyrir eða á meðan á vigtun stendur");
        sentence.NextElementSibling!.TextContent.ShouldBe("Mótshluti 1");
    }

    [Fact]
    public void HasNoSessionHeading_WhenTheMeetHasOne()
    {
        // Arrange
        MeetSchedule schedule = Schedule([Session(1, 9, Group(1, "Konur", Lifter("Anna Jónsdóttir")), Group(2, "Karlar", Lifter("Jón Jónsson")))]);
        RegisterHttpClient(schedule, registeredLifters: [Lifter("Anna Jónsdóttir"), Lifter("Jón Jónsson")]);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.Find("h2#dagskra").ShouldNotBeNull());
        cut.FindAll(".schedule-session").ShouldBeEmpty();
    }

    [Fact]
    public void WhereLine_GivesTheFirstStart_OfAOneDayMeet()
    {
        // Arrange
        MeetSchedule schedule = Schedule([Session(1, 9, Group(1, "Konur", Lifter("Anna Jónsdóttir"))), Session(2, 14, Group(2, "Karlar", Lifter("Jón Jónsson")))]);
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
        MeetSchedule schedule = Schedule([Session(1, 7, Group(1, "Konur", Lifter("Anna Jónsdóttir")))]);
        RegisterHttpClient(schedule, registeredLifters: [Lifter("Anna Jónsdóttir")], endDate: MeetDay.AddDays(1));

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".meet-header-where").TextContent.ShouldBe("24.04.2027 kl. 09:00 - 25.04.2027, Reykjavík"));
    }

    [Fact]
    public void ShowsTheScheduleBelowTheResults_AfterTheMeet()
    {
        // Arrange
        MeetSchedule schedule = Schedule([Session(1, 9, Group(1, "Allar", Lifter("Anna Jónsdóttir")))]);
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
            Attempts: [new MeetAttempt(Discipline.Squat, 1, 150m, true)])
        {
            WeightCategoryMaxWeight = 63m,
        };
        RegisterHttpClient(schedule, registeredLifters: null, participations: [participation], isUpcoming: false, showsRegistrations: false, startDate: new DateOnly(2026, 4, 24));

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll("h2:not(.confirm-dialog-title)").Select(h => h.Id).ShouldBe(["urslit", "dagskra"]));
        cut.FindAll(".section-nav-link").Select(l => l.TextContent.Trim()).ShouldBe(["Úrslit", "Dagskrá"]);
    }

    [Theory]
    [InlineData(true, "Keppni hefst um")]
    [InlineData(false, "Keppni hefst")]
    public void ShowsTheMovedAndTheAnnouncedStart_OfASessionMovedByTheOneBefore(bool isEstimate, string label)
    {
        // Arrange
        MeetScheduleSession late = Session(2, 14, Group(2, "Karlar", Lifter("Jón Jónsson"))) with { MovedStart = At(16, 35), IsMovedStartEstimate = isEstimate };
        RegisterHttpClient(Schedule([Session(1, 9, Group(1, "Konur", Lifter("Anna Jónsdóttir"))), late]), registeredLifters: [Lifter("Anna Jónsdóttir"), Lifter("Jón Jónsson")]);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".schedule-card").Count.ShouldBe(2));
        IElement card = cut.FindAll(".schedule-card")[1];
        card.QuerySelector(".schedule-start-label")!.TextContent.ShouldBe(label);
        card.QuerySelector(".schedule-start-time")!.TextContent.ShouldBe("16:35");
        card.QuerySelector(".schedule-start-was")!.TextContent.ShouldBe("átti að hefjast 16:00");
        card.QuerySelector(".schedule-prep dd")!.TextContent.ShouldBe("14:00–15:30");
        cut.FindAll(".schedule-start-was").Count.ShouldBe(1);
    }

    [Fact]
    public void WhereLine_KeepsTheAnnouncedFirstStart_WhenASessionHasMoved()
    {
        // Arrange
        MeetScheduleSession moved = Session(1, 9, Group(1, "Konur", Lifter("Anna Jónsdóttir"))) with { MovedStart = At(12, 0) };
        RegisterHttpClient(Schedule([moved]), registeredLifters: [Lifter("Anna Jónsdóttir")]);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".meet-header-where").TextContent.ShouldBe("24.04.2027 kl. 11:00, Reykjavík"));
    }

    [Fact]
    public void ShowsEachGroupsLiftStarts_WithUmBeforeTheEstimates()
    {
        // Arrange
        MeetScheduleGroup first = Group(1, "Konur", Lifter("Anna Jónsdóttir")) with
        {
            Lifts =
            [
                new MeetScheduleLift(Discipline.Squat, At(11, 0), IsEstimate: false),
                new MeetScheduleLift(Discipline.Bench, At(12, 40), IsEstimate: true),
                new MeetScheduleLift(Discipline.Deadlift, At(14, 20), IsEstimate: true),
            ],
        };
        MeetScheduleGroup second = Group(2, "Karlar", Lifter("Jón Jónsson")) with { Lifts = [new MeetScheduleLift(Discipline.Squat, At(11, 45), IsEstimate: true)] };
        RegisterHttpClient(Schedule([Session(1, 9, first, second)]), registeredLifters: [Lifter("Anna Jónsdóttir"), Lifter("Jón Jónsson")]);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".schedule-lifts").Select(l => l.TextContent.Trim()).ShouldBe(
            ["Hnébeygja 11:00 · Bekkpressa um 12:40 · Réttstöðulyfta um 14:20", "Hnébeygja um 11:45"]));
    }

    [Fact]
    public void SaysOnceUnderTheEquipmentCheck_ThatTimesWithUmAreEstimates()
    {
        // Arrange
        MeetScheduleLift squat = new(Discipline.Squat, At(11, 0), IsEstimate: false);
        MeetScheduleGroup first = Group(1, "Konur", Lifter("Anna Jónsdóttir")) with { Lifts = [squat] };
        MeetScheduleGroup second = Group(2, "Karlar", Lifter("Jón Jónsson")) with { Lifts = [squat] };
        RegisterHttpClient(Schedule([Session(1, 9, first), Session(2, 14, second)]), registeredLifters: [Lifter("Anna Jónsdóttir"), Lifter("Jón Jónsson")]);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".schedule-estimates").ShouldHaveSingleItem().TextContent
            .ShouldBe("Tímar með „um“ eru áætlaðir og geta færst fram eða aftur."));
        cut.Find(".schedule-estimates").PreviousElementSibling!.ClassList.ShouldContain("schedule-equipment-check");
    }

    [Fact]
    public void ShowsNoLiftLineNoSentenceAndNoExpectedEnd_WhenThereAreNoTimesToShow()
    {
        // Arrange
        MeetScheduleSession session = Session(1, 9, Group(1, "Konur", Lifter("Anna Jónsdóttir"))) with { ExpectedEnd = null };
        RegisterHttpClient(Schedule([session]), registeredLifters: [Lifter("Anna Jónsdóttir")]);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".schedule-prep dt").Select(t => t.TextContent).ShouldBe(["Vigtun"]));
        cut.FindAll(".schedule-lifts").ShouldBeEmpty();
        cut.FindAll(".schedule-estimates").ShouldBeEmpty();
    }

    public void Dispose() => _context.Dispose();

    private static MeetRegisteredLifter Lifter(string name) =>
        new(name, name.ToLowerInvariant().Replace(' ', '-'), "Konur", 1995, "Opinn flokkur", "open", "63", 63m, "Stjarnan", null, new ParticipationCountry("ISL", "IS", "Ísland"), null);

    private static DateTime At(int hour, int minute) => MeetDay.ToDateTime(new TimeOnly(hour, minute));

    private static MeetScheduleGroup Group(int number, string description, params MeetRegisteredLifter[] lifters) =>
        new(number, 1, description, [], lifters);

    private static MeetScheduleSession Session(int number, int weighInHour, params MeetScheduleGroup[] groups) =>
        new(number, number, MeetDay, At(weighInHour, 0), false, At(weighInHour + 1, 30), At(weighInHour + 2, 0), At(weighInHour + 5, 0), null, false, groups);

    private static MeetSchedule Schedule(IReadOnlyList<MeetScheduleSession> sessions, IReadOnlyList<MeetRegisteredLifter>? ungrouped = null, int platformCount = 1) =>
        new(PublishedAt, UpdatedAt, platformCount, [MeetDay], sessions, ungrouped ?? []);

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
