using Bunit;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.Web.Client.Features.Displays;

using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Displays;

public sealed class ScoreboardDisplayPageTests : IDisposable
{
    // The feed runs in the background, which a busy machine can slow beyond bUnit's one-second default.
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(5);
    private static readonly DateTime Now = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly Discipline[] AllLifts = [Discipline.Squat, Discipline.Bench, Discipline.Deadlift];

    private readonly BunitContext _context = new();
    private readonly DisplayApi _api = new();
    private readonly ManualTimeProvider _time = new();
    private readonly HttpClient _client;
    private readonly DisplayFeed _feed;

    public ScoreboardDisplayPageTests()
    {
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        _context.Services.AddSingleton<TimeProvider>(_time);
        _context.Services.AddSingleton<Microsoft.Extensions.Configuration.IConfiguration>(
            new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build());
        _client = new HttpClient(_api, disposeHandler: false) { BaseAddress = new Uri("https://api.example.com") };
        _feed = new DisplayFeed(_client, _time);
        _context.Services.AddSingleton(_feed);
    }

    public void Dispose()
    {
        _context.Dispose();
        _feed.Dispose();
        _client.Dispose();
        _api.Dispose();
    }

    [Fact]
    public void ShowsTheLifterClubClassLiftWeightAndClock()
    {
        // Arrange
        IRenderedComponent<ScoreboardDisplayPage> cut = Render();

        // Act
        _api.Push(State(Birkir(), clock: new AttemptClock(Now.AddSeconds(-18), null)));

        // Assert
        cut.WaitForAssertion(() => cut.Find(".sb-name").TextContent.ShouldBe("Birkir Hauksson"), Patience);
        cut.Find(".sb-club").TextContent.ShouldContain("Breiðablik");
        cut.Find(".sb-club .team-logo").ShouldNotBeNull();
        cut.FindAll(".sb-meta > span").Skip(1).Select(s => s.TextContent).ShouldBe(["83 kg flokkur", "Réttstöðulyfta, 2. tilraun"]);
        cut.Find(".sb-kg").TextContent.ShouldStartWith("262,5");
        cut.Find(".sb-clock").TextContent.ShouldContain("0:42");
        cut.FindAll(".sb-disc").ShouldNotBeEmpty();
        cut.FindAll(".sb-stake span").ShouldBeEmpty();
        cut.FindAll("button, nav, input").ShouldBeEmpty();
    }

    [Fact]
    public void TagsARecordAttemptWithTheRecord_AndThePlaceAGoodLiftGives()
    {
        // Arrange
        IRenderedComponent<ScoreboardDisplayPage> cut = Render();

        // Act
        _api.Push(State(Birkir() with { CurrentRecord = 260m, PlaceIfGood = 1 }));

        // Assert
        cut.WaitForAssertion(
            () => cut.FindAll(".sb-stake span").Select(s => s.TextContent).ShouldBe(["★ Reynir við Íslandsmet, nú 260,0 kg", "Fer í 1. sæti"]),
            Patience);
    }

    [Fact]
    public void TurnsWhiteWithGildLyfta_AfterANewGoodMark_WithoutTagsOrACurrentRow()
    {
        // Arrange
        IRenderedComponent<ScoreboardDisplayPage> cut = Render();
        _api.Push(State(Birkir() with { CurrentRecord = 260m, PlaceIfGood = 1 }));
        cut.WaitForAssertion(() => cut.Find(".sb-name").TextContent.ShouldBe("Birkir Hauksson"), Patience);

        // Act
        DisplayLifter marked = Birkir() with { Attempts = Marks([true, true, null], current: null) };
        _api.Push(State(Nokkvi(), mark: new DisplayMark(marked, true, Now)));

        // Assert
        cut.WaitForAssertion(() => cut.Find(".sb-top").ClassList.ShouldContain("sb-top--good"), Patience);
        cut.Find(".sb-name").TextContent.ShouldBe("Birkir Hauksson");
        cut.Find(".sb-verdict").TextContent.ShouldBe("Gild lyfta");
        cut.FindAll(".sb-stake span").ShouldBeEmpty();
        cut.FindAll(".sb-row--current").ShouldBeEmpty();
    }

    [Fact]
    public void TurnsRedWithOgildLyfta_AfterANewFailedMark()
    {
        // Arrange
        IRenderedComponent<ScoreboardDisplayPage> cut = Render();
        _api.Push(State(Birkir()));
        cut.WaitForAssertion(() => cut.Find(".sb-name").TextContent.ShouldBe("Birkir Hauksson"), Patience);

        // Act
        DisplayLifter marked = Birkir() with { Attempts = Marks([true, false, null], current: null) };
        _api.Push(State(Nokkvi(), mark: new DisplayMark(marked, false, Now)));

        // Assert
        cut.WaitForAssertion(() => cut.Find(".sb-top").ClassList.ShouldContain("sb-top--bad"), Patience);
        cut.Find(".sb-verdict").TextContent.ShouldBe("Ógild lyfta");
    }

    [Fact]
    public void ListsTheGroupByClass_WithEveryAttemptTotalAndPlace()
    {
        // Arrange
        IRenderedComponent<ScoreboardDisplayPage> cut = Render();

        // Act
        _api.Push(State(Birkir()));

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".sb-board tbody tr").Count.ShouldBe(5), Patience);
        cut.FindAll(".sb-board thead th").Select(t => t.TextContent).ShouldBe(
            ["Nr.", "Nafn", "Félag", "Hnébeygja", "Bekkpressa", "Réttstöðulyfta", "Samtala", "Sæti"]);
        cut.FindAll(".sb-class td").Select(t => t.TextContent).ShouldBe(["Karlar 83 kg, opinn flokkur", "Karlar 93 kg, opinn flokkur"]);
        AngleSharp.Dom.IElement andri = cut.FindAll(".sb-board tbody tr")[1];
        andri.QuerySelectorAll("td").Select(t => t.TextContent).ShouldBe(
            ["1", "Andri Steinarsson", "KFR", "215,0", "225,0", "232,5", "140,0", "147,5", string.Empty, "240,0", string.Empty, string.Empty, "612,5", "1"]);
        andri.QuerySelectorAll(".sb-a").Select(a => a.ClassList.Skip(1).Single()).ShouldBe(
            ["sb-a--good", "sb-a--good", "sb-a--bad", "sb-a--good", "sb-a--good", "sb-a--good"]);
        cut.FindAll(".sb-board tbody tr")[4].QuerySelectorAll(".sb-a")[^1].ClassList.ShouldContain("sb-a--pending");
    }

    [Fact]
    public void MarksTheCurrentRowAndRound_AndTheNextRowWithNaestur()
    {
        // Arrange
        IRenderedComponent<ScoreboardDisplayPage> cut = Render();

        // Act
        _api.Push(State(Birkir()));

        // Assert
        cut.WaitForAssertion(() => cut.Find(".sb-row--current").TextContent.ShouldContain("Birkir Hauksson"), Patience);
        cut.Find(".sb-row--current .sb-a--now").TextContent.ShouldBe("262,5");
        AngleSharp.Dom.IElement next = cut.Find(".sb-row--next");
        next.TextContent.ShouldContain("Nökkvi Rúnarsson");
        next.QuerySelector(".sb-tag")!.TextContent.ShouldBe("Næstur");
    }

    [Fact]
    public void MarksTheNextRowWithNaest_ForAWoman()
    {
        // Arrange
        IRenderedComponent<ScoreboardDisplayPage> cut = Render();
        DisplayState state = State(Birkir());

        // Act
        _api.Push(state with { Next = new DisplayNextLifter(10, "Nökkvi Rúnarsson", "f", 265m) });

        // Assert
        cut.WaitForAssertion(() => cut.Find(".sb-row--next .sb-tag").TextContent.ShouldBe("Næst"), Patience);
    }

    [Fact]
    public void LeavesOutThePlaceColumn_WhenPlacesAreNotCalculated()
    {
        // Arrange
        IRenderedComponent<ScoreboardDisplayPage> cut = Render();

        // Act
        _api.Push(State(Birkir()) with { CalcPlaces = false });

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".sb-board tbody tr").Count.ShouldBe(5), Patience);
        cut.FindAll(".sb-board thead th").Select(t => t.TextContent).ShouldNotContain("Sæti");
        cut.FindAll(".sb-board tbody tr")[1].QuerySelectorAll("td").Length.ShouldBe(13);
    }

    [Fact]
    public void ShowsClassThreeAttemptsBestAndPlace_InAOneLiftMeet()
    {
        // Arrange
        IRenderedComponent<ScoreboardDisplayPage> cut = Render();
        DisplayLifter lifter = Birkir() with { Discipline = Discipline.Bench, Weight = 80m };
        DisplayRow row = new(2, 7, "Móeiður Hilmarsdóttir", "f", "STJ", "69", "open", [Bench(1, 77.5m, true), Bench(2, 80m, null), Bench(3, null, null)], 77.5m, 2);

        // Act
        _api.Push(State(lifter) with { Disciplines = [Discipline.Bench], Rows = [row] });

        // Assert
        cut.WaitForAssertion(
            () => cut.FindAll(".sb-board thead th").Select(t => t.TextContent).ShouldBe(
                ["Nr.", "Nafn", "Félag", "Flokkur", "1. tilraun", "2. tilraun", "3. tilraun", "Besta", "Sæti"]),
            Patience);
        cut.FindAll(".sb-class").ShouldBeEmpty();
        cut.Find(".sb-board tbody tr").QuerySelectorAll("td").Select(t => t.TextContent).ShouldBe(
            ["7", "Móeiður Hilmarsdóttir", "STJ", "69 kg", "77,5", "80,0", string.Empty, "77,5", "2"]);
    }

    [Fact]
    public void ShowsTheMeetsTitle_OnceThePlatformIsFinished()
    {
        // Arrange
        IRenderedComponent<ScoreboardDisplayPage> cut = Render();

        // Act
        _api.Push(State(null) with { Next = null, Rows = [] });

        // Assert
        cut.WaitForAssertion(() => cut.Find(".sb-title").TextContent.ShouldBe("Bikarmót"), Patience);
        cut.FindAll(".sb-board").ShouldBeEmpty();
    }

    [Fact]
    public void SaysTheLinkNoLongerWorks_WhenTheKeyIsGone()
    {
        // Arrange
        _api.Gone = true;

        // Act
        IRenderedComponent<ScoreboardDisplayPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".sb-message").TextContent.ShouldBe("Þessi tengill virkar ekki lengur."), Patience);
    }

    [Fact]
    public void ShowsTheBreakInTheTopBand_AndTintsWhoLiftsFirst()
    {
        // Arrange
        IRenderedComponent<ScoreboardDisplayPage> cut = Render();

        // Act
        _api.Push(State(Birkir()) with { Wait = Break() });

        // Assert
        cut.WaitForAssertion(() => cut.Find(".sb-wait-what").TextContent.ShouldBe("Hlé, bekkpressa hefst eftir"), Patience);
        cut.Find(".sb-wait-time").TextContent.ShouldBe("9:42");
        cut.FindAll(".sb-name").ShouldBeEmpty();
        cut.FindAll(".sb-row--current").ShouldBeEmpty();
        cut.FindAll(".sb-row--next").ShouldHaveSingleItem().QuerySelector(".sb-nm")!.TextContent.ShouldBe("Birkir HaukssonNæstur");
    }

    [Theory]
    [InlineData(2, "Mótshluti 2, keppni hefst kl.")]
    [InlineData(null, "Keppni hefst kl.")]
    public void ShowsTheStartBeforeASession_WithoutABoardBeforeTheFirstMark(int? session, string heading)
    {
        // Arrange
        IRenderedComponent<ScoreboardDisplayPage> cut = Render();

        // Act
        _api.Push(State(Birkir()) with { Wait = BeforeSession(session), Rows = [] });

        // Assert
        cut.WaitForAssertion(() => cut.Find(".sb-wait-what").TextContent.ShouldBe(heading), Patience);
        cut.Find(".sb-wait-time").TextContent.ShouldBe("16:00");
        cut.FindAll(".sb-board").ShouldBeEmpty();
    }

    [Fact]
    public void ListsTheGroupWithoutATint_WhenNobodyHasAnOpenerYet()
    {
        // Arrange
        IRenderedComponent<ScoreboardDisplayPage> cut = Render();

        // Act
        _api.Push(State(null) with { Wait = Break(), Next = null });

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".sb-board tbody tr:not(.sb-class)").Count.ShouldBe(3), Patience);
        cut.Find(".sb-wait-time").TextContent.ShouldBe("9:42");
        cut.FindAll(".sb-row--next").ShouldBeEmpty();
    }

    [Fact]
    public void GoesBackToTheFirstLifter_WhenTheWaitRunsOut()
    {
        // Arrange
        IRenderedComponent<ScoreboardDisplayPage> cut = Render();
        _api.Push(State(Birkir()) with { Wait = Break(), IsWaiting = true });
        cut.WaitForAssertion(() => cut.Find(".sb-wait-time"), Patience);

        // Act
        _time.Advance(TimeSpan.FromSeconds(582));

        // Assert
        cut.WaitForAssertion(() => cut.Find(".sb-name").TextContent.ShouldBe("Birkir Hauksson"), Patience);
        cut.FindAll(".sb-wait-time").ShouldBeEmpty();
        cut.FindAll(".sb-clock").ShouldBeEmpty();
        cut.Find(".sb-row--current .sb-nm").TextContent.ShouldBe("Birkir Hauksson");
        cut.Find(".sb-row--next .sb-nm").TextContent.ShouldStartWith("Nökkvi Rúnarsson");
    }

    [Fact]
    public void ShowsTheVerdictFirst_ThenTheWait()
    {
        // Arrange
        IRenderedComponent<ScoreboardDisplayPage> cut = Render();
        _api.Push(State(Birkir()));
        cut.WaitForAssertion(() => cut.Find(".sb-name"), Patience);
        _api.Push(State(Birkir(), mark: new DisplayMark(Nokkvi(), true, Now)) with { Wait = Break() });
        cut.WaitForAssertion(() => cut.Find(".sb-top--good"), Patience);
        cut.Find(".sb-row--next .sb-nm").TextContent.ShouldStartWith("Birkir Hauksson");

        // Act
        _time.Advance(TimeSpan.FromSeconds(5));

        // Assert
        cut.WaitForAssertion(() => cut.Find(".sb-wait-time").TextContent.ShouldBe("9:37"), Patience);
    }

    [Theory]
    [InlineData(true, "Mótshluti 2, keppni hefst um")]
    [InlineData(false, "Mótshluti 2, keppni hefst kl.")]
    public void ShowsTheMovedAndTheAnnouncedStart_DuringTheWaitBeforeASession(bool isEstimate, string heading)
    {
        // Arrange
        IRenderedComponent<ScoreboardDisplayPage> cut = Render();
        PlatformWait wait = BeforeSession(2) with { Until = Now.AddHours(16).AddMinutes(35), AnnouncedStart = Now.AddHours(16), IsEstimate = isEstimate };

        // Act
        _api.Push(State(Birkir()) with { Wait = wait, Rows = [] });

        // Assert
        cut.WaitForAssertion(() => cut.Find(".sb-wait-what").TextContent.ShouldBe(heading), Patience);
        cut.Find(".sb-wait-time").TextContent.ShouldBe("16:35");
        cut.Find(".sb-wait-was").TextContent.ShouldBe("átti að hefjast 16:00");
    }

    private static DisplayRowAttempt Bench(short round, decimal? weight, bool? good) => new(Discipline.Bench, round, weight, good);

    private static PlatformWait Break(Discipline lift = Discipline.Bench) =>
        new(PlatformWaitKind.Break, lift, null, Now.AddSeconds(582), Now.AddSeconds(402), null, false);

    private static PlatformWait BeforeSession(int? session) =>
        new(PlatformWaitKind.BeforeSession, Discipline.Squat, session, Now.AddHours(16), Now.AddHours(16).AddMinutes(-3), null, false);

    private static IReadOnlyList<DisplayAttemptMark> Marks(bool?[] marks, int? current) =>
        [.. marks.Select((m, i) => new DisplayAttemptMark((short)(i + 1), m, i + 1 == current))];

    private static DisplayLifter Birkir() =>
        new(2, "Birkir Hauksson", "m", "Breiðablik", "BRE", "breidablik.png", "83", Discipline.Deadlift, 2, 262.5m, Marks([true, null, null], current: 2), null, null, RackSettings.None);

    private static DisplayLifter Nokkvi() =>
        new(10, "Nökkvi Rúnarsson", "m", "Breiðablik", "BRE", null, "93", Discipline.Deadlift, 2, 265m, Marks([true, null, null], current: 2), null, null, RackSettings.None);

    private static DisplayRowAttempt[] Attempts(decimal?[] squat, decimal?[] bench, decimal?[] deadlift, bool?[] deadliftMarks) =>
    [
        .. squat.Select((w, i) => new DisplayRowAttempt(Discipline.Squat, (short)(i + 1), w is decimal s ? Math.Abs(s) : null, w is decimal g ? g > 0 : null)),
        .. bench.Select((w, i) => new DisplayRowAttempt(Discipline.Bench, (short)(i + 1), w is decimal s ? Math.Abs(s) : null, w is decimal g ? g > 0 : null)),
        .. deadlift.Select((w, i) => new DisplayRowAttempt(Discipline.Deadlift, (short)(i + 1), w, deadliftMarks[i])),
    ];

    // Negative weights are failed attempts.
    private static DisplayState State(DisplayLifter? current, AttemptClock? clock = null, DisplayMark? mark = null) =>
        new(
            "Bikarmót",
            1,
            current,
            false,
            clock,
            new DisplayNextLifter(10, "Nökkvi Rúnarsson", "m", 265m),
            mark,
            null,
            Now,
            [],
            AllLifts,
            true,
            [
                new(1, 1, "Andri Steinarsson", "m", "KFR", "83", "open", Attempts([215m, 225m, -232.5m], [140m, 147.5m, null], [240m, null, null], [true, null, null]), 612.5m, 1),
                new(2, 2, "Birkir Hauksson", "m", "BRE", "83", "open", Attempts([205m, 215m, 220m], [135m, 142.5m, 145m], [245m, 262.5m, null], [true, null, null]), 610m, 2),
                new(10, 10, "Nökkvi Rúnarsson", "m", "BRE", "93", "open", Attempts([220m, 230m, -237.5m], [145m, 150m, -155m], [255m, 265m, null], [true, null, null]), 0m, 0),
            ],
            Wait: null);

    private IRenderedComponent<ScoreboardDisplayPage> Render() =>
        _context.Render<ScoreboardDisplayPage>(p => p.Add(c => c.Key, DisplayApi.Key));
}
