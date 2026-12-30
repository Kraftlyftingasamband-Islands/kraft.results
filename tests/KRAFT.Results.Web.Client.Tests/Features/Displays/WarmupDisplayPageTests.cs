using Bunit;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.Web.Client.Features.Displays;

using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Displays;

public sealed class WarmupDisplayPageTests : IDisposable
{
    // The feed runs in the background, which a busy machine can slow beyond bUnit's one-second default.
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(5);
    private static readonly DateTime Now = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    private readonly BunitContext _context = new();
    private readonly DisplayApi _api = new();
    private readonly ManualTimeProvider _time = new();
    private readonly HttpClient _client;
    private readonly DisplayFeed _feed;

    public WarmupDisplayPageTests()
    {
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        _context.Services.AddSingleton<TimeProvider>(_time);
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
    public void ShowsTheGroupLiftRoundAndTheCurrentLifterWithWeightAndClock()
    {
        // Arrange
        IRenderedComponent<WarmupDisplayPage> cut = Render();

        // Act
        _api.Push(State(Warmup(round: 2)) with { Clock = new AttemptClock(Now.AddSeconds(-18), null) });

        // Assert
        cut.WaitForAssertion(() => cut.Find(".wu-name").TextContent.ShouldBe("Birkir Hauksson"), Patience);
        cut.Find(".wu-where").TextContent.ShouldBe("Holl 1Hnébeygja, 2. umferð");
        cut.Find(".wu-kg").TextContent.ShouldBe("200,0");
        cut.Find(".wu-time").TextContent.ShouldBe("0:42");
        cut.FindAll("button, nav, input").ShouldBeEmpty();
    }

    [Fact]
    public void ShowsNoClock_WhileWaitingForTheGroupToStart()
    {
        // Arrange
        IRenderedComponent<WarmupDisplayPage> cut = Render();

        // Act
        _api.Push(State(Warmup(round: 1)) with { IsWaiting = true });

        // Assert
        cut.WaitForAssertion(() => cut.Find(".wu-name").TextContent.ShouldBe("Birkir Hauksson"), Patience);
        cut.Find(".wu-time").TextContent.ShouldBeEmpty();
    }

    [Fact]
    public void ListsTheLiftersLeftInTheRound_WithLiftsUntilTheirTurn_TheNextMarked()
    {
        // Arrange
        IRenderedComponent<WarmupDisplayPage> cut = Render();

        // Act
        _api.Push(State(Warmup(round: 2)));

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".wu-left li").Count.ShouldBe(2), Patience);
        cut.FindAll(".wu-left li").Select(l => l.TextContent).ShouldBe(["1Fannar Gíslason202,5", "2Hákon Leifsson205,0"]);
        cut.FindAll(".wu-left li.wu-next").ShouldHaveSingleItem().TextContent.ShouldContain("Fannar Gíslason");
    }

    [Fact]
    public void ListsTheWeightsInForTheNextRound_AndTheMinuteLeftOfAnyoneOwingOne()
    {
        // Arrange
        IRenderedComponent<WarmupDisplayPage> cut = Render();

        // Act
        _api.Push(State(Warmup(round: 2)));

        // Assert
        cut.WaitForAssertion(() => cut.Find(".wu-middle h3").TextContent.ShouldBe("3. umferð"), Patience);
        cut.Find(".wu-middle .wu-sub").TextContent.ShouldBe("Þyngdir sem eru komnar");
        cut.FindAll(".wu-middle li").Select(l => l.TextContent).ShouldBe(["Andri Steinarsson187,5", "Dagur Elíassonvantar 0:38", "Egill Arnarssonvantar"]);
        cut.FindAll(".wu-middle li.wu-owe").Count.ShouldBe(2);
    }

    [Fact]
    public void CountsTheOwedMinuteDown_ByTheServersTime_StoppingAtZero()
    {
        // Arrange
        IRenderedComponent<WarmupDisplayPage> cut = Render();
        _api.Push(State(Warmup(round: 2)));
        cut.WaitForAssertion(() => cut.FindAll(".wu-middle li")[1].TextContent.ShouldEndWith("0:38"), Patience);

        // Act
        _time.Advance(TimeSpan.FromSeconds(60));

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".wu-middle li")[1].TextContent.ShouldEndWith("vantar 0:00"), Patience);
    }

    [Fact]
    public void InTheThirdRound_ShowsTheGroupsOpenersForTheNextLift()
    {
        // Arrange
        IRenderedComponent<WarmupDisplayPage> cut = Render();
        WarmupOpeners bench = new(1, Discipline.Bench, [new("Andri Steinarsson", 110m, null), new("Dagur Elíasson", null, null)]);

        // Act
        _api.Push(State(Warmup(round: 3) with { NextRound = [], NextLift = bench }));

        // Assert
        cut.WaitForAssertion(() => cut.Find(".wu-middle h3").TextContent.ShouldBe("Bekkpressa"), Patience);
        cut.Find(".wu-middle .wu-sub").TextContent.ShouldBe("Holl 1, opnunarþyngdir");
        cut.FindAll(".wu-middle li").Select(l => l.TextContent).ShouldBe(["1Andri Steinarsson110,0", "2Dagur Elíassonvantar"]);
    }

    [Fact]
    public void LeavesTheMiddleEmpty_InTheThirdRoundOfTheGroupsLastLift()
    {
        // Arrange
        IRenderedComponent<WarmupDisplayPage> cut = Render();

        // Act
        _api.Push(State(Warmup(round: 3) with { NextRound = [], NextLift = null }));

        // Assert
        cut.WaitForAssertion(() => cut.Find(".wu-name").TextContent.ShouldBe("Birkir Hauksson"), Patience);
        cut.Find(".wu-middle").TextContent.Trim().ShouldBeEmpty();
    }

    [Fact]
    public void ShowsTheNextGroupsOpeners_UnderTheLiftsLeftBeforeItStarts()
    {
        // Arrange
        IRenderedComponent<WarmupDisplayPage> cut = Render();

        // Act
        _api.Push(State(Warmup(round: 2)));

        // Assert
        cut.WaitForAssertion(() => cut.Find(".wu-group h3").TextContent.ShouldBe("Holl 2 eftir 14 lyftur"), Patience);
        cut.Find(".wu-group .wu-sub").TextContent.ShouldBe("Hnébeygja, opnunarþyngdir");
        cut.FindAll(".wu-group li").Select(l => l.TextContent).ShouldBe(["1Magni Þórarinsson185,0", "2Nökkvi Rúnarssonvantar"]);
    }

    [Theory]
    [InlineData(1, "Holl 2 eftir 4 lyftur", "Opnunarþyngdir læsast eftir 1 lyftu")]
    [InlineData(3, "Holl 2 eftir 4 lyftur", "Opnunarþyngdir læsast eftir 3 lyftur")]
    public void SaysHowManyLiftsRemain_UntilTheNextGroupsOpenersLock(int untilLock, string heading, string line)
    {
        // Arrange
        IRenderedComponent<WarmupDisplayPage> cut = Render();

        // Act
        _api.Push(State(Warmup(round: 3) with { LiftsLeft = 4, LiftsUntilLock = untilLock }));

        // Assert
        cut.WaitForAssertion(() => cut.Find(".wu-group h3").TextContent.ShouldBe(heading), Patience);
        cut.Find(".wu-group .wu-sub").TextContent.ShouldBe(line);
    }

    [Fact]
    public void ReadsOneLift_WhenOneLiftIsLeft()
    {
        // Arrange
        IRenderedComponent<WarmupDisplayPage> cut = Render();

        // Act
        _api.Push(State(Warmup(round: 3) with { LiftsLeft = 1 }));

        // Assert
        cut.WaitForAssertion(() => cut.Find(".wu-group h3").TextContent.ShouldBe("Holl 2 eftir 1 lyftu"), Patience);
    }

    [Fact]
    public void SaysTheLiftIsTheLast_WhenNoGroupFollows()
    {
        // Arrange
        IRenderedComponent<WarmupDisplayPage> cut = Render();

        // Act
        _api.Push(State(Warmup(round: 3) with { NextGroup = null }));

        // Assert
        cut.WaitForAssertion(() => cut.Find(".wu-group h3").TextContent.ShouldBe("Síðasta lyftan á pallinum"), Patience);
        cut.FindAll(".wu-group li").ShouldBeEmpty();
    }

    [Fact]
    public void UsesSmallerRows_InAMeetOfOneLift()
    {
        // Arrange
        IRenderedComponent<WarmupDisplayPage> cut = Render();

        // Act
        _api.Push(State(Warmup(round: 1) with { IsSingleLift = true }));

        // Assert
        cut.WaitForAssertion(() => cut.Find(".wu").ClassList.ShouldContain("wu--compact"), Patience);
    }

    [Fact]
    public void ShowsTheMeetTitle_WhenThePlatformIsFinished()
    {
        // Arrange
        IRenderedComponent<WarmupDisplayPage> cut = Render();

        // Act
        _api.Push(State(null) with { Current = null, Next = null });

        // Assert
        cut.WaitForAssertion(() => cut.Find(".wu-title").TextContent.ShouldBe("Bikarmót"), Patience);
        cut.FindAll("li").ShouldBeEmpty();
    }

    [Fact]
    public void KeepsThePicture_WithAMark_WhenTheConnectionDrops()
    {
        // Arrange
        IRenderedComponent<WarmupDisplayPage> cut = Render();
        _api.Push(State(Warmup(round: 2)));
        cut.WaitForAssertion(() => cut.Find(".wu-name").TextContent.ShouldBe("Birkir Hauksson"), Patience);

        // Act
        _api.Latest.Drop();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".wu-lost").HasAttribute("hidden").ShouldBeFalse(), Patience);
        cut.Find(".wu-name").TextContent.ShouldBe("Birkir Hauksson");
    }

    [Fact]
    public void SaysTheLinkNoLongerWorks_ForAKeyTheApiDoesNotKnow()
    {
        // Arrange
        _api.Gone = true;

        // Act
        IRenderedComponent<WarmupDisplayPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".wu-message").TextContent.ShouldBe("Þessi tengill virkar ekki lengur."), Patience);
    }

    [Fact]
    public void ShowsTheBreakInTheTop_AndTheWholeGroupWithItsDeadline()
    {
        // Arrange
        IRenderedComponent<WarmupDisplayPage> cut = Render();

        // Act
        _api.Push(State(Warmup(round: 1) with { Openers = GroupOpeners() }) with { Wait = Break() });

        // Assert
        cut.WaitForAssertion(() => cut.Find(".wu-wait-what").TextContent.ShouldBe("Hlé, bekkpressa hefst eftir"), Patience);
        cut.Find(".wu-time").TextContent.ShouldBe("9:42");
        cut.FindAll(".wu-name, .wu-kg").ShouldBeEmpty();
        cut.Find(".wu-left h3").TextContent.ShouldBe("Holl 1");
        cut.Find(".wu-left .wu-sub").TextContent.ShouldBe("Opnunarþyngdir læsast eftir 6:42");
        cut.FindAll(".wu-left li").Select(l => l.TextContent).ShouldBe(["1Birkir Hauksson110,0", "2Dagur Elíassonvantar"]);
        cut.Find(".wu-group h3").TextContent.ShouldBe("Holl 2 eftir 14 lyftur");
        cut.Find(".wu-middle h3").TextContent.ShouldBe("2. umferð");
    }

    [Theory]
    [InlineData(2, "Mótshluti 2, keppni hefst kl.")]
    [InlineData(null, "Keppni hefst kl.")]
    public void ShowsTheStartAndTheTimeOpenersLock_BeforeASession(int? session, string heading)
    {
        // Arrange
        IRenderedComponent<WarmupDisplayPage> cut = Render();

        // Act
        _api.Push(State(Warmup(round: 1) with { Openers = GroupOpeners() }) with { Wait = BeforeSession(session) });

        // Assert
        cut.WaitForAssertion(() => cut.Find(".wu-wait-what").TextContent.ShouldBe(heading), Patience);
        cut.Find(".wu-time").TextContent.ShouldBe("16:00");
        cut.Find(".wu-left .wu-sub").TextContent.ShouldBe("Opnunarþyngdir læsast kl. 15:57");
    }

    [Fact]
    public void SaysTheOpenersAreLocked_OnceTheDeadlineHasPassed()
    {
        // Arrange
        IRenderedComponent<WarmupDisplayPage> cut = Render();
        _api.Push(State(Warmup(round: 1) with { Openers = GroupOpeners() }) with { Wait = Break() });
        cut.WaitForAssertion(() => cut.Find(".wu-wait-what"), Patience);

        // Act
        _time.Advance(TimeSpan.FromSeconds(403));

        // Assert
        cut.WaitForAssertion(() => cut.Find(".wu-left .wu-sub").TextContent.ShouldBe("Opnunarþyngdir eru læstar"), Patience);
    }

    [Fact]
    public void GoesBackToTheFirstLifterWithoutAClock_WhenTheWaitRunsOut()
    {
        // Arrange
        IRenderedComponent<WarmupDisplayPage> cut = Render();
        _api.Push(State(Warmup(round: 1) with { Openers = GroupOpeners() }) with { Wait = Break(), IsWaiting = true });
        cut.WaitForAssertion(() => cut.Find(".wu-wait-what"), Patience);

        // Act
        _time.Advance(TimeSpan.FromSeconds(582));

        // Assert
        cut.WaitForAssertion(() => cut.Find(".wu-name").TextContent.ShouldBe("Birkir Hauksson"), Patience);
        cut.Find(".wu-time").TextContent.ShouldBeEmpty();
        cut.Find(".wu-left h3").TextContent.ShouldBe("Eftir í umferðinni");
    }

    [Theory]
    [InlineData(true, "Mótshluti 2, keppni hefst um")]
    [InlineData(false, "Mótshluti 2, keppni hefst kl.")]
    public void ShowsTheMovedAndTheAnnouncedStart_DuringTheWaitBeforeASession(bool isEstimate, string heading)
    {
        // Arrange
        IRenderedComponent<WarmupDisplayPage> cut = Render();
        PlatformWait wait = BeforeSession(2) with { Until = Now.AddHours(16).AddMinutes(35), AnnouncedStart = Now.AddHours(16), IsEstimate = isEstimate };

        // Act
        _api.Push(State(Warmup(round: 1) with { Openers = GroupOpeners() }) with { Wait = wait });

        // Assert
        cut.WaitForAssertion(() => cut.Find(".wu-wait-what").TextContent.ShouldBe(heading), Patience);
        cut.Find(".wu-time").TextContent.ShouldBe("16:35");
        cut.Find(".wu-wait-was").TextContent.ShouldBe("átti að hefjast 16:00");
    }

    [Fact]
    public void SaysWhenTheNextGroupsSessionStarts_OnceItsStartHasMoved()
    {
        // Arrange
        IRenderedComponent<WarmupDisplayPage> cut = Render();
        DisplayWarmup warmup = Warmup(round: 1) with { NextGroupStart = new WarmupStart(Now.AddHours(16).AddMinutes(35), Now.AddHours(16)) };

        // Act
        _api.Push(State(warmup));

        // Assert
        cut.WaitForAssertion(() => cut.Find(".wu-group .wu-sub").TextContent.ShouldBe("Keppni hefst um 16:35, átti að hefjast 16:00"), Patience);
    }

    private static WarmupOpeners GroupOpeners() =>
        new(1, Discipline.Bench, [new("Birkir Hauksson", 110m, null), new("Dagur Elíasson", null, null)]);

    private static PlatformWait Break(Discipline lift = Discipline.Bench) =>
        new(PlatformWaitKind.Break, lift, null, Now.AddSeconds(582), Now.AddSeconds(402), null, false);

    private static PlatformWait BeforeSession(int? session) =>
        new(PlatformWaitKind.BeforeSession, Discipline.Squat, session, Now.AddHours(16), Now.AddHours(16).AddMinutes(-3), null, false);

    private static DisplayWarmup Warmup(short round) =>
        new(
            1,
            Discipline.Squat,
            round,
            [new("Fannar Gíslason", 202.5m, 1), new("Hákon Leifsson", 205m, 2)],
            [new("Andri Steinarsson", 187.5m, null), new("Dagur Elíasson", null, Now.AddSeconds(-22)), new("Egill Arnarsson", null, null)],
            null,
            new WarmupOpeners(2, Discipline.Squat, [new("Magni Þórarinsson", 185m, null), new("Nökkvi Rúnarsson", null, null)]),
            14,
            null,
            false,
            null,
            NextGroupStart: null);

    private static DisplayState State(DisplayWarmup? warmup) =>
        new(
            "Bikarmót",
            1,
            new DisplayLifter(2, "Birkir Hauksson", "m", "Breiðablik", "BRE", null, "83", Discipline.Squat, 2, 200m, [new(1, true, false), new(2, null, true), new(3, null, false)], null, null, RackSettings.None),
            false,
            null,
            null,
            null,
            warmup,
            Now,
            [],
            [Discipline.Squat, Discipline.Bench, Discipline.Deadlift],
            true,
            [],
            Wait: null);

    private IRenderedComponent<WarmupDisplayPage> Render() =>
        _context.Render<WarmupDisplayPage>(p => p.Add(c => c.Key, DisplayApi.Key));
}
