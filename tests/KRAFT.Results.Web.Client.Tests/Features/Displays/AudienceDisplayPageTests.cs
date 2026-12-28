using Bunit;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.Web.Client.Features.Displays;

using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Displays;

public sealed class AudienceDisplayPageTests : IDisposable
{
    // The feed runs in the background, which a busy machine can slow beyond bUnit's one-second default.
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(5);
    private static readonly DateTime Now = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    private readonly BunitContext _context = new();
    private readonly DisplayApi _api = new();
    private readonly ManualTimeProvider _time = new();
    private readonly HttpClient _client;
    private readonly DisplayFeed _feed;

    public AudienceDisplayPageTests()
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
    public void ShowsTheLifterWeightAttemptsClockAndNext()
    {
        // Arrange
        IRenderedComponent<AudienceDisplayPage> cut = Render();

        // Act
        _api.Push(State(Lifter("Birkir Hauksson", 262.5m, [true, null, null], current: 2), clock: new AttemptClock(Now.AddSeconds(-18), null)));

        // Assert
        cut.WaitForAssertion(() => cut.Find(".aud-name").TextContent.ShouldBe("Birkir Hauksson"), Patience);
        cut.Find(".aud-club span").TextContent.ShouldBe("Breiðablik");
        cut.Find(".aud-kg").TextContent.ShouldBe("262,5");
        cut.Find(".aud-time").TextContent.ShouldBe("0:42");
        cut.FindAll(".aud-pip").Select(p => p.ClassList.Skip(1).SingleOrDefault()).ShouldBe(["aud-pip--good", "aud-pip--current", null]);
        cut.FindAll(".aud-disc").Count.ShouldBe(7);
        cut.Find(".aud-next").TextContent.ShouldContain("Næst");
        cut.FindAll(".aud-next strong").Select(s => s.TextContent).ShouldBe(["Tinna Rúnarsdóttir", "265,0"]);
        cut.FindAll("button, nav, input").ShouldBeEmpty();
        cut.FindAll(".aud-record").ShouldBeEmpty();
    }

    [Fact]
    public void GivesTheBarItsDrawnWidth_SoAHeavyBarIsScaledToFitItsColumn()
    {
        // Arrange
        IRenderedComponent<AudienceDisplayPage> cut = Render();

        // Act
        _api.Push(State(Lifter("Birkir Hauksson", 400m, [true, null, null], current: 2)));

        // Assert
        cut.WaitForAssertion(() => cut.Find(".aud-bar").GetAttribute("style").ShouldBe("--bar-width:13.95"), Patience);
    }

    [Fact]
    public void Shows1Minute_BeforeTheBarIsReady()
    {
        // Arrange
        IRenderedComponent<AudienceDisplayPage> cut = Render();

        // Act
        _api.Push(State(Lifter("Birkir Hauksson", 200m, [null, null, null], current: 1)));

        // Assert
        cut.WaitForAssertion(() => cut.Find(".aud-time").TextContent.ShouldBe("1:00"), Patience);
    }

    [Fact]
    public void ShowsTheLifterWithoutAClock_WhileWaitingForTheGroupToStart()
    {
        // Arrange
        IRenderedComponent<AudienceDisplayPage> cut = Render();

        // Act
        _api.Push(State(Lifter("Birkir Hauksson", 200m, [null, null, null], current: 1)) with { IsWaiting = true });

        // Assert
        cut.WaitForAssertion(() => cut.Find(".aud-name").TextContent.ShouldBe("Birkir Hauksson"), Patience);
        cut.Find(".aud-time").TextContent.ShouldBeEmpty();
    }

    [Fact]
    public void ShowsTheRecordMark_ForARecordAttempt()
    {
        // Arrange
        IRenderedComponent<AudienceDisplayPage> cut = Render();

        // Act
        _api.Push(State(Lifter("Birkir Hauksson", 262.5m, [true, null, null], current: 2) with { CurrentRecord = 260m }));

        // Assert
        cut.WaitForAssertion(() => cut.Find(".aud-record").TextContent.ShouldBe("★ Íslandsmet"), Patience);
    }

    [Fact]
    public void ShowsTheMeetTitle_WhenThePlatformIsFinished()
    {
        // Arrange
        IRenderedComponent<AudienceDisplayPage> cut = Render();

        // Act
        _api.Push(State(null) with { Next = null });

        // Assert
        cut.WaitForAssertion(() => cut.Find(".aud-title").TextContent.ShouldBe("Bikarmót"), Patience);
    }

    [Fact]
    public void TurnsWhiteWithGild_AfterANewGoodMark_ForFiveSeconds()
    {
        // Arrange
        IRenderedComponent<AudienceDisplayPage> cut = Render();
        DisplayLifter birkir = Lifter("Birkir Hauksson", 262.5m, [true, null, null], current: 2);
        _api.Push(State(birkir));
        cut.WaitForAssertion(() => cut.Find(".aud-name").TextContent.ShouldBe("Birkir Hauksson"), Patience);

        // Act
        DisplayLifter marked = Lifter("Birkir Hauksson", 262.5m, [true, true, null], current: null);
        _api.Push(State(Lifter("Nökkvi Rúnarsson", 265m, [true, null, null], current: 2, gender: "m"), mark: new DisplayMark(marked, true, Now)));

        // Assert
        cut.WaitForAssertion(() => cut.Find(".aud-s").ClassList.ShouldContain("aud-s--good"), Patience);
        cut.Find(".aud-time").TextContent.ShouldBe("Gild");
        cut.Find(".aud-name").TextContent.ShouldBe("Birkir Hauksson");
        cut.Find(".aud-next").TextContent.ShouldContain("Næstur");
        _time.Advance(TimeSpan.FromSeconds(5));
        cut.WaitForAssertion(() => cut.Find(".aud-name").TextContent.ShouldBe("Nökkvi Rúnarsson"), Patience);
        cut.Find(".aud-s").ClassList.ShouldNotContain("aud-s--good");
    }

    [Fact]
    public void TurnsRedWithOgild_AfterANewFailedMark_UntilTheNextBarIsReady()
    {
        // Arrange
        IRenderedComponent<AudienceDisplayPage> cut = Render();
        _api.Push(State(Lifter("Birkir Hauksson", 262.5m, [true, null, null], current: 2)));
        cut.WaitForAssertion(() => cut.Find(".aud-name").TextContent.ShouldBe("Birkir Hauksson"), Patience);
        DisplayMark mark = new(Lifter("Birkir Hauksson", 262.5m, [true, false, null], current: null), false, Now);
        DisplayLifter next = Lifter("Nökkvi Rúnarsson", 265m, [true, null, null], current: 2, gender: "m");
        _api.Push(State(next, mark: mark));
        cut.WaitForAssertion(() => cut.Find(".aud-time").TextContent.ShouldBe("Ógild"), Patience);
        cut.Find(".aud-s").ClassList.ShouldContain("aud-s--bad");

        // Act
        _api.Push(State(next, clock: new AttemptClock(Now, null), mark: mark));

        // Assert
        cut.WaitForAssertion(() => cut.Find(".aud-name").TextContent.ShouldBe("Nökkvi Rúnarsson"), Patience);
    }

    [Fact]
    public void DoesNotShowAVerdict_ForAMarkAlreadyMadeWhenTheScreenOpened()
    {
        // Arrange
        IRenderedComponent<AudienceDisplayPage> cut = Render();
        DisplayMark old = new(Lifter("Birkir Hauksson", 262.5m, [true, true, null], current: null), true, Now.AddMinutes(-1));

        // Act
        _api.Push(State(Lifter("Nökkvi Rúnarsson", 265m, [true, null, null], current: 2), mark: old));

        // Assert
        cut.WaitForAssertion(() => cut.Find(".aud-name").TextContent.ShouldBe("Nökkvi Rúnarsson"), Patience);
        cut.Find(".aud-s").ClassList.ShouldNotContain("aud-s--good");
    }

    [Fact]
    public void KeepsThePicture_WithAConnectionLostMark_WhenTheStreamDrops()
    {
        // Arrange
        IRenderedComponent<AudienceDisplayPage> cut = Render();
        _api.Push(State(Lifter("Birkir Hauksson", 200m, [null, null, null], current: 1)));
        cut.WaitForAssertion(() => cut.Find(".aud-name").TextContent.ShouldBe("Birkir Hauksson"), Patience);

        // Act
        _api.Latest.Drop();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".aud-lost").HasAttribute("hidden").ShouldBeFalse(), Patience);
        cut.Find(".aud-lost").TextContent.ShouldBe("Samband rofið");
        cut.Find(".aud-name").TextContent.ShouldBe("Birkir Hauksson");
    }

    [Fact]
    public void RecoversByItself_AfterTheStreamDrops()
    {
        // Arrange
        IRenderedComponent<AudienceDisplayPage> cut = Render();
        _api.Push(State(Lifter("Birkir Hauksson", 200m, [null, null, null], current: 1)));
        cut.WaitForAssertion(() => cut.Find(".aud-name").TextContent.ShouldBe("Birkir Hauksson"), Patience);
        _api.Latest.Drop();
        cut.WaitForAssertion(() => cut.Find(".aud-lost").HasAttribute("hidden").ShouldBeFalse(), Patience);

        // Act
        _time.Advance(TimeSpan.FromSeconds(10));
        cut.WaitForAssertion(() => _api.StreamRequests.ShouldBe(2), Patience);
        _api.Push(State(Lifter("Nökkvi Rúnarsson", 265m, [null, null, null], current: 1)));

        // Assert
        cut.WaitForAssertion(() => cut.Find(".aud-name").TextContent.ShouldBe("Nökkvi Rúnarsson"), Patience);
        cut.Find(".aud-lost").HasAttribute("hidden").ShouldBeTrue();
    }

    [Fact]
    public void SaysTheLinkNoLongerWorks_ForAKeyTheApiDoesNotKnow()
    {
        // Arrange
        _api.Gone = true;

        // Act
        IRenderedComponent<AudienceDisplayPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".aud-message").TextContent.ShouldBe("Þessi tengill virkar ekki lengur."), Patience);
        cut.Find(".aud-lost").HasAttribute("hidden").ShouldBeTrue();
    }

    [Fact]
    public void SharesOneStream_BetweenScreensOfTheSameKey()
    {
        // Arrange
        IRenderedComponent<AudienceDisplayPage> first = Render();
        first.WaitForAssertion(() => _api.StreamRequests.ShouldBe(1), Patience);

        // Act
        IRenderedComponent<AudienceDisplayPage> second = Render();
        _api.Push(State(Lifter("Birkir Hauksson", 200m, [null, null, null], current: 1)));

        // Assert
        first.WaitForAssertion(() => first.Find(".aud-name").TextContent.ShouldBe("Birkir Hauksson"), Patience);
        second.WaitForAssertion(() => second.Find(".aud-name").TextContent.ShouldBe("Birkir Hauksson"), Patience);
        _api.StreamRequests.ShouldBe(1);
    }

    private static DisplayLifter Lifter(string name, decimal weight, bool?[] marks, int? current, string gender = "f") =>
        new(1, name, gender, "Breiðablik", "BRE", null, "83", Discipline.Deadlift, (short)(current ?? 1), weight, [.. marks.Select((m, i) => new DisplayAttemptMark((short)(i + 1), m, i + 1 == current))], null, null, RackSettings.None);

    private static DisplayState State(DisplayLifter? current, AttemptClock? clock = null, DisplayMark? mark = null) =>
        new("Bikarmót", 1, current, false, clock, new DisplayNextLifter(2, "Tinna Rúnarsdóttir", "f", 265m), mark, null, Now, [], [Discipline.Squat, Discipline.Bench, Discipline.Deadlift], true, []);

    private IRenderedComponent<AudienceDisplayPage> Render() =>
        _context.Render<AudienceDisplayPage>(p => p.Add(c => c.Key, DisplayApi.Key));
}
