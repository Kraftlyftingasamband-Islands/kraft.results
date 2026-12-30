using Bunit;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.Web.Client.Features.Displays;

using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Displays;

public sealed class LoadersDisplayPageTests : IDisposable
{
    // The feed runs in the background, which a busy machine can slow beyond bUnit's one-second default.
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(5);
    private static readonly DateTime Now = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    private readonly BunitContext _context = new();
    private readonly DisplayApi _api = new();
    private readonly ManualTimeProvider _time = new();
    private readonly HttpClient _client;
    private readonly DisplayFeed _feed;

    public LoadersDisplayPageTests()
    {
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        _context.Services.AddSingleton<TimeProvider>(_time);
        _client = new HttpClient(_api, disposeHandler: false) { BaseAddress = new Uri("https://api.example.com") };
        _feed = new DisplayFeed(_client, _time);
        _context.Services.AddSingleton(_feed);
    }

    public static TheoryData<RackSettings, Discipline, string> UpcomingLines() => new()
    {
        { RackSettings.None with { SquatRackHeight = 12, SquatRackPosition = SquatRackPosition.LeftIn, SquatNote = "Kalla" }, Discipline.Squat, "Statíf 12, vinstri inn" },
        { RackSettings.None, Discipline.Squat, "Statíf –" },
        { RackSettings.None with { BenchRackHeight = 6, BenchSafetyHeight = 3, BenchBlocksCm = 5, BenchNote = "Kalla" }, Discipline.Bench, "Statíf 6, öryggi 3, blokkir 5\u00a0cm" },
        { RackSettings.None, Discipline.Bench, "Statíf –, öryggi –" },
        { RackSettings.None with { BenchRackHeight = 8, BenchSafetyHeight = 4, BenchLiftOff = false }, Discipline.Bench, "Statíf 8, öryggi 4, ályfting: nei" },
        { RackSettings.None with { BenchRackHeight = 6, BenchSafetyHeight = 3, BenchBlocksCm = 5, BenchLiftOff = false }, Discipline.Bench, "Statíf 6, öryggi 3, blokkir 5\u00a0cm, ályfting: nei" },
        { RackSettings.None with { SquatRackHeight = 12, BenchLiftOff = false }, Discipline.Squat, "Statíf 12, bein" },
        { new RackSettings(14, SquatRackPosition.In, "a", 7, 3, 10, "b", BenchLiftOff: false), Discipline.Deadlift, string.Empty },
    };

    public void Dispose()
    {
        _context.Dispose();
        _feed.Dispose();
        _client.Dispose();
        _api.Dispose();
    }

    [Fact]
    public void ShowsTheLifterWeightLabelledDiscsAndSquatSettings()
    {
        // Arrange
        IRenderedComponent<LoadersDisplayPage> cut = Render();
        RackSettings settings = RackSettings.None with { SquatRackHeight = 14, SquatRackPosition = SquatRackPosition.In, BenchRackHeight = 7, BenchLiftOff = false };

        // Act
        _api.Push(State(Lifter("Birkir Hauksson", 200m, Discipline.Squat, settings)));

        // Assert
        cut.WaitForAssertion(() => cut.Find(".ld-name").TextContent.ShouldBe("Birkir Hauksson"), Patience);
        cut.Find(".ld-kg").TextContent.ShouldBe("200,0");
        cut.FindAll(".ld-disc").Select(d => d.TextContent).ShouldBe(["25", "25", "25", "10", "2,5"]);
        Settings(cut).ShouldBe([("Statíf", "14"), ("Staða", "Inn")]);
        cut.FindAll(".ld-note").ShouldBeEmpty();
        cut.FindAll("button, nav, input").ShouldBeEmpty();
    }

    [Fact]
    public void ShowsTheSquatNote_BelowTheSettings()
    {
        // Arrange
        IRenderedComponent<LoadersDisplayPage> cut = Render();
        RackSettings settings = RackSettings.None with { SquatNote = "Þarf aðstoð", BenchNote = "Ekki þessi" };

        // Act
        _api.Push(State(Lifter("Birkir Hauksson", 200m, Discipline.Squat, settings)));

        // Assert
        cut.WaitForAssertion(() => cut.Find(".ld-note").TextContent.ShouldBe("Þarf aðstoð"), Patience);
    }

    [Fact]
    public void ShowsTheBenchRackSafetyBlocksAndNote()
    {
        // Arrange
        IRenderedComponent<LoadersDisplayPage> cut = Render();
        RackSettings settings = new(14, SquatRackPosition.In, "Ekki þessi", 7, 3, 10, "Þarf aðstoð við að lyfta úr statífi");

        // Act
        _api.Push(State(Lifter("Fannar Gíslason", 132.5m, Discipline.Bench, settings)));

        // Assert
        cut.WaitForAssertion(() => Settings(cut).ShouldBe([("Statíf", "7"), ("Öryggi", "3"), ("Blokkir", "10\u00a0cm"), ("Ályfting", "Já")]), Patience);
        cut.Find(".ld-note").TextContent.ShouldBe("Þarf aðstoð við að lyfta úr statífi");
    }

    [Fact]
    public void ShowsADashForEachSettingNotFilledIn_AndLeavesOutEmptyBlocks()
    {
        // Arrange
        IRenderedComponent<LoadersDisplayPage> cut = Render();

        // Act
        _api.Push(State(Lifter("Fannar Gíslason", 132.5m, Discipline.Bench, RackSettings.None with { BenchNote = "  " })));

        // Assert
        cut.WaitForAssertion(() => Settings(cut).ShouldBe([("Statíf", "–"), ("Öryggi", "–"), ("Ályfting", "Já")]), Patience);
        cut.FindAll(".ld-note").ShouldBeEmpty();
    }

    [Fact]
    public void ShowsALiftOffLikeTheOtherSettings()
    {
        // Arrange
        IRenderedComponent<LoadersDisplayPage> cut = Render();

        // Act
        _api.Push(State(Lifter("Örn Sýnisson", 130m, Discipline.Bench, RackSettings.None with { BenchRackHeight = 7, BenchSafetyHeight = 3 })));

        // Assert
        cut.WaitForAssertion(() => Settings(cut)[^1].ShouldBe(("Ályfting", "Já")), Patience);
        cut.FindAll(".ld-no").ShouldBeEmpty();
    }

    [Fact]
    public void MakesNoLiftOffStandOut_AsTheLastSetting()
    {
        // Arrange
        IRenderedComponent<LoadersDisplayPage> cut = Render();
        RackSettings settings = RackSettings.None with { BenchRackHeight = 6, BenchSafetyHeight = 3, BenchBlocksCm = 5, BenchLiftOff = false };

        // Act
        _api.Push(State(Lifter("Birna Prufudóttir", 62.5m, Discipline.Bench, settings)));

        // Assert
        cut.WaitForAssertion(() => Settings(cut).ShouldBe([("Statíf", "6"), ("Öryggi", "3"), ("Blokkir", "5\u00a0cm"), ("Ályfting", "Nei")]), Patience);
        cut.FindAll(".ld-no").ShouldHaveSingleItem().TextContent.ShouldBe("Nei");
    }

    [Fact]
    public void KeepsAnUpcomingLiftersNoLiftOff_ApartFromTheTextThatIsCut()
    {
        // Arrange
        IRenderedComponent<LoadersDisplayPage> cut = Render();
        DisplayUpcomingLifter with = new(5, "Embla Sýnisdóttir", "f", 70m, Discipline.Bench, RackSettings.None with { BenchRackHeight = 7, BenchSafetyHeight = 3 });
        DisplayUpcomingLifter without = new(8, "Dagur Dæmason", "m", 115m, Discipline.Bench, RackSettings.None with { BenchRackHeight = 8, BenchSafetyHeight = 4, BenchLiftOff = false });

        // Act
        _api.Push(State(Lifter("Fannar Gíslason", 132.5m, Discipline.Bench, RackSettings.None), [with, without]));

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".ld-up").Count.ShouldBe(2), Patience);
        cut.FindAll(".ld-up").Select(u => u.QuerySelector(".ld-up-no")?.TextContent).ShouldBe([null, "ályfting: nei"]);
        cut.FindAll(".ld-up-line").Select(l => l.TextContent.TrimEnd()).ShouldBe(["Statíf 7, öryggi 3", "Statíf 8, öryggi 4,"]);
    }

    [Fact]
    public void ShowsALargePictureBesideThePosition_ForTheCurrentSquatLifter()
    {
        // Arrange
        IRenderedComponent<LoadersDisplayPage> cut = Render();
        RackSettings settings = RackSettings.None with { SquatRackHeight = 16, SquatRackPosition = SquatRackPosition.LeftIn };

        // Act
        _api.Push(State(Lifter("Máni Mátulegur", 212.5m, Discipline.Squat, settings)));

        // Assert
        cut.WaitForAssertion(() => Settings(cut).ShouldBe([("Statíf", "16"), ("Staða", "Vinstri inn")]), Patience);
        cut.FindAll(".ld-set svg").Count.ShouldBe(1);
        cut.FindAll(".ld-set svg text").Select(t => t.TextContent).ShouldBe(["V", "H"]);
    }

    [Fact]
    public void ShowsBein_ForAHeightWithoutAPosition()
    {
        // Arrange
        IRenderedComponent<LoadersDisplayPage> cut = Render();

        // Act
        _api.Push(State(Lifter("Máni Mátulegur", 212.5m, Discipline.Squat, RackSettings.None with { SquatRackHeight = 9 })));

        // Assert
        cut.WaitForAssertion(() => Settings(cut).ShouldBe([("Statíf", "9"), ("Staða", "Bein")]), Patience);
        cut.FindAll(".ld-set svg").Count.ShouldBe(1);
    }

    [Fact]
    public void ShowsNoPicture_WithoutSettings_OrForTheBenchPress()
    {
        // Arrange
        IRenderedComponent<LoadersDisplayPage> cut = Render();

        // Act
        _api.Push(State(Lifter("Embla Sýnisdóttir", 130m, Discipline.Squat, RackSettings.None)));

        // Assert
        cut.WaitForAssertion(() => Settings(cut).ShouldBe([("Statíf", "–"), ("Staða", "–")]), Patience);
        cut.FindAll("svg").ShouldBeEmpty();

        // Act
        _api.Push(State(Lifter("Embla Sýnisdóttir", 130m, Discipline.Bench, RackSettings.None with { BenchRackHeight = 5 }), []));

        // Assert
        cut.WaitForAssertion(() => Settings(cut).Count.ShouldBe(3), Patience);
        cut.FindAll("svg").ShouldBeEmpty();
    }

    [Fact]
    public void ShowsNoPositionOrPicture_ForStraightWithoutAHeight()
    {
        // Arrange
        IRenderedComponent<LoadersDisplayPage> cut = Render();
        RackSettings settings = RackSettings.None with { SquatRackPosition = SquatRackPosition.Straight };
        DisplayUpcomingLifter upcoming = new(5, "Lóa Tilbúna", "f", 105m, Discipline.Squat, settings);

        // Act
        _api.Push(State(Lifter("Embla Sýnisdóttir", 130m, Discipline.Squat, settings), [upcoming]));

        // Assert
        cut.WaitForAssertion(() => Settings(cut).ShouldBe([("Statíf", "–"), ("Staða", "–")]), Patience);
        cut.Find(".ld-up-set").TextContent.ShouldBe("Statíf –");
        cut.FindAll("svg").ShouldBeEmpty();
    }

    [Fact]
    public void ShowsThePositionAndItsPicture_ForAPositionOtherThanStraightWithoutAHeight()
    {
        // Arrange
        IRenderedComponent<LoadersDisplayPage> cut = Render();
        RackSettings settings = RackSettings.None with { SquatRackPosition = SquatRackPosition.RightIn };

        // Act
        _api.Push(State(Lifter("Embla Sýnisdóttir", 130m, Discipline.Squat, settings)));

        // Assert
        cut.WaitForAssertion(() => Settings(cut).ShouldBe([("Statíf", "–"), ("Staða", "Hægri inn")]), Patience);
        cut.FindAll(".ld-set svg").Count.ShouldBe(1);
    }

    [Fact]
    public void ShowsASmallPictureForUpcomingSquatLiftersWithAPosition_AndNoneForTheBenchPress()
    {
        // Arrange
        IRenderedComponent<LoadersDisplayPage> cut = Render();
        DisplayUpcomingLifter first = new(5, "Lóa Tilbúna", "f", 105m, Discipline.Squat, RackSettings.None with { SquatRackHeight = 9 });
        DisplayUpcomingLifter second = new(8, "Dagur Dæmason", "m", 187.5m, Discipline.Bench, RackSettings.None with { BenchRackHeight = 14 });

        // Act
        _api.Push(State(Lifter("Fannar Gíslason", 132.5m, Discipline.Bench, RackSettings.None), [first, second]));

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".ld-up").Count.ShouldBe(2), Patience);
        cut.FindAll(".ld-up").Select(u => u.QuerySelectorAll("svg").Length).ShouldBe([1, 0]);
        cut.FindAll(".ld-up-set")[0].TextContent.ShouldBe("Statíf 9, bein");
    }

    [Fact]
    public void ShowsNoSettingsOrNote_ForTheDeadlift()
    {
        // Arrange
        IRenderedComponent<LoadersDisplayPage> cut = Render();

        // Act
        _api.Push(State(Lifter("Kjartan Orri Bjarkason", 327.5m, Discipline.Deadlift, new RackSettings(14, SquatRackPosition.In, "a", 7, 3, 10, "b", BenchLiftOff: false))));

        // Assert
        cut.WaitForAssertion(() => cut.Find(".ld-name").TextContent.ShouldBe("Kjartan Orri Bjarkason"), Patience);
        cut.FindAll(".ld-set").ShouldBeEmpty();
        cut.FindAll(".ld-note").ShouldBeEmpty();
    }

    [Fact]
    public void ShowsTheNextTwoLifters_WithWeightAndTheirOwnLiftsSettings()
    {
        // Arrange
        IRenderedComponent<LoadersDisplayPage> cut = Render();
        DisplayUpcomingLifter first = new(5, "Hákon Leifsson", "m", 135m, Discipline.Bench, RackSettings.None with { BenchRackHeight = 8, BenchSafetyHeight = 4 });
        DisplayUpcomingLifter second = new(8, "Logi Sverrisson", "m", 330m, Discipline.Deadlift, RackSettings.None with { SquatRackHeight = 14 });

        // Act
        _api.Push(State(Lifter("Fannar Gíslason", 132.5m, Discipline.Bench, RackSettings.None), [first, second]));

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".ld-up").Count.ShouldBe(2), Patience);
        cut.FindAll(".ld-up-name").Select(n => n.TextContent).ShouldBe(["Hákon Leifsson", "Logi Sverrisson"]);
        cut.FindAll(".ld-up-kg").Select(n => n.TextContent).ShouldBe(["135,0", "330,0"]);
        cut.FindAll(".ld-up-set").Select(n => n.TextContent).ShouldBe(["Statíf 8, öryggi 4", string.Empty]);
    }

    [Theory]
    [MemberData(nameof(UpcomingLines))]
    public void WritesAnUpcomingLiftersSettings_OnOneLine(RackSettings settings, Discipline discipline, string expected)
    {
        // Arrange
        IRenderedComponent<LoadersDisplayPage> cut = Render();
        DisplayUpcomingLifter upcoming = new(5, "Hákon Leifsson", "m", 135m, discipline, settings);

        // Act
        _api.Push(State(Lifter("Fannar Gíslason", 132.5m, Discipline.Bench, RackSettings.None), [upcoming]));

        // Assert
        cut.WaitForAssertion(() => cut.Find(".ld-up-set").TextContent.ShouldBe(expected), Patience);
    }

    [Fact]
    public void LeavesTheBottomRowEmpty_WhenNoOneComesAfter()
    {
        // Arrange
        IRenderedComponent<LoadersDisplayPage> cut = Render();

        // Act
        _api.Push(State(Lifter("Fannar Gíslason", 132.5m, Discipline.Bench, RackSettings.None), []));

        // Assert
        cut.WaitForAssertion(() => cut.Find(".ld-name").TextContent.ShouldBe("Fannar Gíslason"), Patience);
        cut.Find(".ld-next").Children.ShouldBeEmpty();
    }

    [Fact]
    public void ShowsTheNextLifterAtOnce_AfterAMark()
    {
        // Arrange
        IRenderedComponent<LoadersDisplayPage> cut = Render();
        DisplayLifter birkir = Lifter("Birkir Hauksson", 200m, Discipline.Squat, RackSettings.None);
        _api.Push(State(birkir));
        cut.WaitForAssertion(() => cut.Find(".ld-name").TextContent.ShouldBe("Birkir Hauksson"), Patience);

        // Act
        DisplayMark mark = new(birkir, true, Now);
        _api.Push(State(Lifter("Nökkvi Rúnarsson", 202.5m, Discipline.Squat, RackSettings.None)) with { LastMark = mark });

        // Assert
        cut.WaitForAssertion(() => cut.Find(".ld-name").TextContent.ShouldBe("Nökkvi Rúnarsson"), Patience);
        cut.Find(".ld-kg").TextContent.ShouldBe("202,5");
        cut.Markup.ShouldNotContain("Gild");
    }

    [Fact]
    public void ScalesTheBar_ByItsDrawnWidth_SoTenDiscsOf25FitTheColumn()
    {
        // Arrange
        IRenderedComponent<LoadersDisplayPage> cut = Render();

        // Act
        _api.Push(State(Lifter("Kjartan Orri Bjarkason", 525m, Discipline.Deadlift, RackSettings.None)));

        // Assert
        cut.WaitForAssertion(() => cut.Find(".ld-bar").GetAttribute("style").ShouldBe("--bar-width:62.5"), Patience);
        cut.FindAll(".ld-disc").Count.ShouldBe(10);
    }

    [Fact]
    public void ShowsTheMeetTitle_WhenThePlatformIsFinished()
    {
        // Arrange
        IRenderedComponent<LoadersDisplayPage> cut = Render();

        // Act
        _api.Push(State(null, []) with { Next = null });

        // Assert
        cut.WaitForAssertion(() => cut.Find(".ld-title").TextContent.ShouldBe("Bikarmót"), Patience);
    }

    [Fact]
    public void KeepsThePicture_WithAConnectionLostMark_AndRecoversByItself()
    {
        // Arrange
        IRenderedComponent<LoadersDisplayPage> cut = Render();
        _api.Push(State(Lifter("Birkir Hauksson", 200m, Discipline.Squat, RackSettings.None)));
        cut.WaitForAssertion(() => cut.Find(".ld-name").TextContent.ShouldBe("Birkir Hauksson"), Patience);

        // Act
        _api.Latest.Drop();
        cut.WaitForAssertion(() => cut.Find(".ld-lost").HasAttribute("hidden").ShouldBeFalse(), Patience);
        cut.Find(".ld-lost").TextContent.ShouldBe("Samband rofið");
        cut.Find(".ld-name").TextContent.ShouldBe("Birkir Hauksson");
        _time.Advance(TimeSpan.FromSeconds(10));
        cut.WaitForAssertion(() => _api.StreamRequests.ShouldBe(2), Patience);
        _api.Push(State(Lifter("Nökkvi Rúnarsson", 202.5m, Discipline.Squat, RackSettings.None)));

        // Assert
        cut.WaitForAssertion(() => cut.Find(".ld-name").TextContent.ShouldBe("Nökkvi Rúnarsson"), Patience);
        cut.Find(".ld-lost").HasAttribute("hidden").ShouldBeTrue();
    }

    [Fact]
    public void SaysTheLinkNoLongerWorks_ForAKeyTheApiDoesNotKnow()
    {
        // Arrange
        _api.Gone = true;

        // Act
        IRenderedComponent<LoadersDisplayPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".ld-message").TextContent.ShouldBe("Þessi tengill virkar ekki lengur."), Patience);
    }

    [Fact]
    public void IsUnchangedDuringAWait()
    {
        // Arrange
        IRenderedComponent<LoadersDisplayPage> cut = Render();
        DisplayState state = State(Lifter("Fannar Gíslason", 132.5m, Discipline.Bench, RackSettings.None with { BenchRackHeight = 7 }));
        _api.Push(state);
        cut.WaitForAssertion(() => cut.Markup.ShouldContain("Fannar Gíslason"), Patience);
        string before = cut.Markup;
        PlatformWait wait = new(PlatformWaitKind.Break, Discipline.Bench, null, Now.AddSeconds(582), Now.AddSeconds(402), null, false);

        // Act
        _api.Push(State(Lifter("Máni Mátulegur", 140m, Discipline.Bench, RackSettings.None)) with { Wait = wait });
        cut.WaitForAssertion(() => cut.Markup.ShouldNotBe(before), Patience);
        _api.Push(state with { Wait = wait });

        // Assert
        cut.WaitForAssertion(() => cut.Markup.ShouldBe(before), Patience);
    }

    private static List<(string Label, string Value)> Settings(IRenderedComponent<LoadersDisplayPage> cut) =>
        [.. cut.FindAll(".ld-set > div").Select(d => (d.QuerySelector("span")!.TextContent, d.QuerySelector("b")!.TextContent))];

    private static DisplayLifter Lifter(string name, decimal weight, Discipline discipline, RackSettings settings) =>
        new(1, name, "m", "Breiðablik", "BRE", null, "83", discipline, 1, weight, [new DisplayAttemptMark(1, null, true), new DisplayAttemptMark(2, null, false), new DisplayAttemptMark(3, null, false)], null, null, settings);

    private static DisplayState State(DisplayLifter? current, IReadOnlyList<DisplayUpcomingLifter>? upcoming = null) =>
        new("Bikarmót", 1, current, false, null, new DisplayNextLifter(5, "Hákon Leifsson", "m", 205m), null, null, Now, upcoming ?? [new DisplayUpcomingLifter(5, "Hákon Leifsson", "m", 205m, Discipline.Squat, RackSettings.None)], [Discipline.Squat, Discipline.Bench, Discipline.Deadlift], true, [], Wait: null);

    private IRenderedComponent<LoadersDisplayPage> Render() =>
        _context.Render<LoadersDisplayPage>(p => p.Add(c => c.Key, DisplayApi.Key));
}
