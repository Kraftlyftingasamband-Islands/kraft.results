using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;

using AngleSharp.Dom;
using Bunit;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.Web.Client.Features.Auth;
using KRAFT.Results.Web.Client.Features.Platforms;
using KRAFT.Results.Web.Client.Tests.Features.Users.WaitingRequests;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Platforms;

// The operator screen's correction dialog for lifters of groups other than the one lifting.
public sealed class PlatformOperatorPageTests : IDisposable
{
    private const string Slug = "running-meet";
    private const string LiftOffChoices = "[role=radiogroup][aria-label=Ályfting] label";

    // The feed runs in the background, which a busy machine can slow beyond bUnit's one-second default.
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(5);

    private readonly BunitContext _context = new();
    private readonly PlatformApi _api = new();
    private readonly ManualTimeProvider _time = new();
    private readonly HttpClient _httpClient;
    private int _received;

    public PlatformOperatorPageTests()
    {
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        _context.AddAuthorization().SetAuthorized("operator").SetRoles("MeetOperator");
        _httpClient = new HttpClient(_api, disposeHandler: false) { BaseAddress = new Uri("https://api.example.com") };
        _context.Services.AddSingleton(_httpClient);
        _context.Services.AddSingleton<TimeProvider>(_time);
    }

    public void Dispose()
    {
        _context.Dispose();
        _httpClient.Dispose();
        _api.Dispose();
    }

    [Fact]
    public void ListsAFinishedGroup_AndOpensItsLifterInTheCorrectionDialog()
    {
        // Arrange
        _api.Current = State(position: new PlatformPosition(2, 1, Discipline.Squat, 1));
        IRenderedComponent<PlatformOperatorPage> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".op-others h3").TextContent.ShouldBe("Holl 1, hnébeygja"), Patience);

        // Act
        cut.Find(".op-others .op-link").Click();

        // Assert
        cut.Find(".op-dialog-context").TextContent.ShouldBe("Alda Sif, nr. 4");
        cut.FindAll(".op-dialog-attempt input").Select(i => i.GetAttribute("value")).ShouldBe(["100,0", "105,0", "107,5"]);
        cut.FindAll(".op-dialog-actions button").Select(b => b.TextContent).ShouldNotContain("Sleppa tilraun");
    }

    [Fact]
    public void OffersTheFourPositionsInOrder_StartingOnBein_InTheRackDialog()
    {
        // Arrange
        _api.Current = State(position: new PlatformPosition(2, 1, Discipline.Squat, 1));
        IRenderedComponent<PlatformOperatorPage> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".op-others .op-link").HasAttribute("disabled").ShouldBeFalse(), Patience);

        // Act
        cut.Find(".op-others .op-link").Click();

        // Assert
        cut.FindAll(".op-dialog-heading").Select(h => h.TextContent).ShouldContain("Hnébeygjustatíf");
        cut.Find(".op-dialog-pos > span").TextContent.ShouldBe("Staða");
        cut.Find("[role=radiogroup]").GetAttribute("aria-label").ShouldBe("Hnébeygja, staða");
        cut.FindAll("[role=radio] span").Select(s => s.TextContent).ShouldBe(["Bein", "Inn", "Vinstri inn", "Hægri inn"]);
        cut.Find("[role=radio][aria-checked=true] span").TextContent.ShouldBe("Bein");
    }

    [Theory]
    [InlineData(14, null, "Bein", "Statíf 14, bein")]
    [InlineData(11, SquatRackPosition.LeftIn, "Vinstri inn", "Statíf 11, vinstri inn")]
    [InlineData(null, SquatRackPosition.In, "Inn", "inn")]
    public void ShowsThePictureWithItsName_InThePositionColumn_AndTextInTheLine(int? height, SquatRackPosition? position, string column, string line)
    {
        // Arrange
        RackSettings settings = RackSettings.None with { SquatRackHeight = height, SquatRackPosition = position };
        _api.Current = State(new PlatformPosition(1, 1, Discipline.Squat, 1), settings);

        // Act
        IRenderedComponent<PlatformOperatorPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll("tr.op-row--current td").Count.ShouldBe(8), Patience);
        IElement cell = cut.FindAll("tr.op-row--current td")[6];
        cell.QuerySelectorAll("svg").Length.ShouldBe(1);
        cell.QuerySelectorAll("svg text").ShouldBeEmpty();
        cell.TextContent.Trim().ShouldBe(column);
        cut.Find(".op-current .op-muted").TextContent.ShouldBe(line);
        cut.Find(".op-current").QuerySelectorAll("svg").ShouldBeEmpty();
    }

    [Theory]
    [InlineData(null)]
    [InlineData(SquatRackPosition.Straight)]
    public void ShowsADashAndNoPicture_WhenNoPositionIsShown(SquatRackPosition? position)
    {
        // Arrange
        RackSettings settings = RackSettings.None with { SquatRackPosition = position };
        _api.Current = State(new PlatformPosition(1, 1, Discipline.Squat, 1), settings);

        // Act
        IRenderedComponent<PlatformOperatorPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll("tr.op-row--current td").Count.ShouldBe(8), Patience);
        IElement cell = cut.FindAll("tr.op-row--current td")[6];
        cell.QuerySelectorAll("svg").ShouldBeEmpty();
        cell.TextContent.ShouldBe("–");
    }

    [Theory]
    [InlineData(Discipline.Bench, "Öryggi", "4")]
    [InlineData(Discipline.Deadlift, "", "")]
    public void ShowsNoPicture_OutsideTheSquat(Discipline lift, string heading, string column)
    {
        // Arrange
        RackSettings settings = RackSettings.None with { SquatRackHeight = 14, SquatRackPosition = SquatRackPosition.In, BenchSafetyHeight = 4 };
        _api.Current = State(new PlatformPosition(1, 1, lift, 1), settings);

        // Act
        IRenderedComponent<PlatformOperatorPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll("tr.op-row--current td").Count.ShouldBe(8), Patience);
        cut.FindAll(".op-main .op-table th")[6].TextContent.ShouldBe(heading);
        cut.FindAll("tr.op-row--current td")[6].TextContent.ShouldBe(column);
        cut.FindAll(".op-table svg").ShouldBeEmpty();
    }

    [Fact]
    public void KeepsThePositionColumnOfThePrintedOrderAsText()
    {
        // Arrange
        RackSettings settings = RackSettings.None with { SquatRackHeight = 14, SquatRackPosition = SquatRackPosition.In };
        _api.Current = State(new PlatformPosition(1, 1, Discipline.Squat, 1), settings);

        // Act
        IRenderedComponent<PlatformOperatorPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".op-print tbody td")[3].TextContent.ShouldBe("Inn"), Patience);
        cut.FindAll(".op-print svg").ShouldBeEmpty();
    }

    [Fact]
    public void PrentaRodPrintsTheOrderSheet_OnA4PortraitWithA15MmMargin()
    {
        // Arrange
        BunitJSModuleInterop print = _context.JSInterop
            .SetupModule("./Components/PrintSheets.razor.js")
            .SetupModule(invocation => invocation.Identifier == "attach");
        print.Mode = JSRuntimeMode.Loose;
        _api.Current = State(new PlatformPosition(1, 1, Discipline.Squat, 1));
        IRenderedComponent<PlatformOperatorPage> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".print-sheets > .op-print"), Patience);

        // Assert
        Eventually.Assert(() => print.VerifyInvoke("listen").Arguments.Skip(1).ShouldBe(["portrait", 15]));
    }

    [Fact]
    public void PrentaRod_HasNoBlazorClickHandler_AndTheScriptListensBeforeAnyPress()
    {
        // Arrange
        BunitJSModuleInterop print = _context.JSInterop
            .SetupModule("./Components/PrintSheets.razor.js")
            .SetupModule(invocation => invocation.Identifier == "attach");
        print.Mode = JSRuntimeMode.Loose;
        _api.Current = State(new PlatformPosition(1, 1, Discipline.Squat, 1));

        // Act
        IRenderedComponent<PlatformOperatorPage> cut = Render();

        // Assert
        Eventually.Assert(() => print.VerifyInvoke("listen").Arguments[0].ShouldBeOfType<ElementReference>());
        Should.Throw<MissingEventHandlerException>(() => cut.Find(".op-print-button").Click());
        print.Invocations["print"].ShouldBeEmpty();
    }

    [Fact]
    public void PrentaRod_StaysEnabled_WhileTheConnectionIsLost()
    {
        // Arrange
        _api.Current = State(new PlatformPosition(1, 1, Discipline.Squat, 1));
        IRenderedComponent<PlatformOperatorPage> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".op-print-button"), Patience);

        // Act
        _api.EndStreams();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".op-root").ClassList.ShouldContain("op-root--off"), Patience);
        cut.Find(".op-print-button").HasAttribute("disabled").ShouldBeFalse();
        cut.Find(".op-start").HasAttribute("disabled").ShouldBeTrue();
    }

    [Fact]
    public void HasNeitherButtonNorSheet_OnceThePlatformIsFinished()
    {
        // Arrange
        _api.Current = State(position: null);

        // Act
        IRenderedComponent<PlatformOperatorPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".op-title"), Patience);
        cut.FindAll(".op-print-button").ShouldBeEmpty();
        cut.FindAll(".op-print").ShouldBeEmpty();
    }

    [Fact]
    public void ShowsTheTitleAndUndoInOneHeader_WithTheNoticeUnderIt_OnceThePlatformIsFinished()
    {
        // Arrange
        _api.Current = State(position: null);

        // Act
        IRenderedComponent<PlatformOperatorPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".op-header"), Patience);
        IElement header = cut.Find(".op-header");
        header.QuerySelector("h1.op-title")!.TextContent.ShouldBe("Running Meet");
        header.QuerySelector(".op-spacer").ShouldNotBeNull();
        header.QuerySelectorAll("button").ShouldHaveSingleItem().ClassList.ShouldContain("op-undo");
        header.NextElementSibling!.TextContent.ShouldBe("Pallur 1: öllum lyftum er lokið.");
    }

    [Fact]
    public void NamesTheLastMarkOnUndo_AndSendsItsId_OnceThePlatformIsFinished()
    {
        // Arrange
        _api.Current = State(position: null) with { Undo = new PlatformUndoAction(7, PlatformActionKind.Mark, "Jón", 3, 200m, true) };
        IRenderedComponent<PlatformOperatorPage> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".op-undo").HasAttribute("disabled").ShouldBeFalse(), Patience);
        IElement button = cut.Find(".op-undo");
        button.QuerySelector(".op-undo-label")!.TextContent.ShouldBe("Afturkalla: Gild, Jón 200,0");
        button.GetAttribute("title").ShouldBe("Afturkalla: Gild, Jón 200,0");
        button.QuerySelector("kbd")!.TextContent.ShouldBe("Ctrl Z");

        // Act
        button.Click();

        // Assert
        Eventually.Assert(() => SentUndos().ShouldBe([7]));
    }

    [Fact]
    public void DisablesUndo_WithNothingToUndo_OnceThePlatformIsFinished()
    {
        // Arrange
        _api.Current = State(position: null);

        // Act
        IRenderedComponent<PlatformOperatorPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".op-undo"), Patience);
        cut.Find(".op-undo-label").TextContent.ShouldBe("Afturkalla");
        cut.Find(".op-undo").HasAttribute("disabled").ShouldBeTrue();
    }

    [Fact]
    public async Task ShowsTheErrorUnderTheHeader_WhenAPressFails_OnceThePlatformIsFinished()
    {
        // Arrange
        _api.PostAnswer = () => Task.FromResult(Conflict(ErrorCodes.PlatformsUndoNotNewest));
        _api.Current = State(position: null) with { Undo = Undoable(7) };
        IRenderedComponent<PlatformOperatorPage> cut = Render();
        await cut.WaitForAssertionAsync(() => cut.Find(".op-undo").HasAttribute("disabled").ShouldBeFalse(), Patience);

        // Act
        await cut.InvokeAsync(() => cut.Instance.PressAsync("undo"));

        // Assert
        cut.Find(".op-header + .op-error").TextContent.ShouldBe("Staðan hefur breyst. Ekkert var afturkallað.");
    }

    [Fact]
    public void ShowsTheRunningPlatformAgain_WhenTheLastMarkIsTakenBack()
    {
        // Arrange
        _api.Current = State(position: null) with { Undo = Undoable(7) };
        IRenderedComponent<PlatformOperatorPage> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".op-undo").HasAttribute("disabled").ShouldBeFalse(), Patience);

        // Act
        _api.Push(State(new PlatformPosition(1, 1, Discipline.Deadlift, 3)));

        // Assert
        cut.WaitForAssertion(() => cut.Find(".op-name").TextContent.ShouldBe("Bergdís"), Patience);
        cut.Find(".op-header h2").TextContent.ShouldBe("Réttstöðulyfta, 3. umferð");
        cut.FindAll(".op-title").ShouldBeEmpty();
    }

    [Theory]
    [InlineData("current group")]
    [InlineData("another group")]
    [InlineData("finished platform")]
    public void OffersAnExtraAttempt_OnlyOnTheAttemptsTheStateFlags(string where)
    {
        // Arrange
        PlatformState state = State(where == "finished platform" ? null : new PlatformPosition(2, 1, Discipline.Squat, 3));
        PlatformTableRow row = state.OtherGroups[0].Rows[0] with
        {
            Marked = [new(Discipline.Squat, 1, 100m, true), new(Discipline.Squat, 2, 105m, true), new(Discipline.Squat, 3, 107.5m, false, ExtraAttemptOffered: true)],
        };
        _api.Current = where == "current group"
            ? state with { Table = [row], OtherGroups = [] }
            : state with { Table = [], OtherGroups = [state.OtherGroups[0] with { Rows = [row] }] };
        IRenderedComponent<PlatformOperatorPage> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".op-link").HasAttribute("disabled").ShouldBeFalse(), Patience);

        // Act
        cut.Find(".op-link").Click();

        // Assert
        cut.FindAll(".op-dialog-attempt:not(.op-dialog-opener)")
            .Select(a => a.QuerySelectorAll("button").Any(b => b.TextContent == "Aukatilraun"))
            .ShouldBe([false, false, true]);
    }

    [Fact]
    public void SendsTheExtraAttempt_ForAFinishedPlatformsLastAttempt()
    {
        // Arrange
        PlatformState state = State(position: null);
        PlatformTableRow row = state.OtherGroups[0].Rows[0] with { Marked = [new(Discipline.Deadlift, 3, 200m, true, ExtraAttemptOffered: true)] };
        _api.Current = state with { OtherGroups = [state.OtherGroups[0] with { Rows = [row] }] };
        IRenderedComponent<PlatformOperatorPage> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".op-others .op-link").HasAttribute("disabled").ShouldBeFalse(), Patience);
        cut.Find(".op-others .op-link").Click();

        // Act
        cut.FindAll(".op-dialog-attempt button").Single(b => b.TextContent == "Aukatilraun").Click();

        // Assert
        Eventually.Assert(() => _api.Posts.ShouldHaveSingleItem());
        (string action, string body) = _api.Posts.Single();
        action.ShouldBe($"/meets/{Slug}/platforms/1/extra-attempts");
        JsonSerializer.Deserialize<LiftCommand>(body, JsonSerializerOptions.Web).ShouldBe(new LiftCommand(11, Discipline.Deadlift, 3));
    }

    [Fact]
    public void OrdersTheSheets_FromWhatIsLifting_ThenToCome_ThenFinished()
    {
        // Arrange
        PlatformSessionGroup[] groups =
        [
            new(1, [SessionLifter(11, 1, "Alda")]),
            new(2, [SessionLifter(12, 2, "Bergdís")]),
        ];
        _api.Current = SheetState(new PlatformPosition(2, 1, Discipline.Bench, 1), groups);

        // Act
        IRenderedComponent<PlatformOperatorPage> cut = Render();

        // Assert
        cut.WaitForAssertion(
            () => string.Join('\n', Headings(cut)).ShouldBe(string.Join(
                '\n',
                "Pallur 1, holl 2 · Bekkpressa",
                "Pallur 1, holl 1 · Réttstöðulyfta",
                "Pallur 1, holl 2 · Réttstöðulyfta",
                "Pallur 1, holl 1 · Hnébeygja",
                "Pallur 1, holl 2 · Hnébeygja",
                "Pallur 1, holl 1 · Bekkpressa")),
            Patience);
    }

    [Theory]
    [InlineData(100.0, true, false, "100,0 gild")]
    [InlineData(102.5, false, false, "102,5 ógild")]
    [InlineData(105.0, null, false, "105,0")]
    [InlineData(107.5, null, true, "–")]
    [InlineData(null, null, false, "")]
    public void ShowsARound_InItsBox(double? weight, bool? good, bool skipped, string box)
    {
        // Arrange
        PlatformSessionLifter lifter = SessionLifter(12, 7, "Bergdís", null, null, false, new PlatformAttemptCell(1, (decimal?)weight, good, skipped), new(2, null, null), new(3, null, null));
        _api.Current = SheetState(new PlatformPosition(1, 1, Discipline.Squat, 1), new PlatformSessionGroup(1, [lifter]));

        // Act
        IRenderedComponent<PlatformOperatorPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".op-print tbody tr").QuerySelectorAll(".op-box").Select(td => td.TextContent).ShouldBe([box, string.Empty, string.Empty]), Patience);
    }

    [Fact]
    public void HeadsEachSheet_WithTheTitleTheTimeAndTheRackColumnsOfItsLift()
    {
        // Arrange
        _api.Current = State(new PlatformPosition(1, 1, Discipline.Squat, 1)) with { ServerNow = new DateTime(2027, 4, 24, 14, 5, 0, DateTimeKind.Utc) };

        // Act
        IRenderedComponent<PlatformOperatorPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".op-print").Count.ShouldBe(3), Patience);
        IReadOnlyList<IElement> sheets = cut.FindAll(".op-print");
        sheets.Select(s => s.QuerySelector("h1")!.TextContent).ShouldAllBe(title => title == "Running Meet");
        sheets.Select(s => s.QuerySelectorAll("p")[1].TextContent).ShouldAllBe(time => time == "Staðan 24.04.2027 kl. 14:05");
        sheets.Select(s => string.Join('|', s.QuerySelectorAll("th").Select(th => th.TextContent))).ShouldBe(
        [
            "Nr.|Nafn|Statíf|Staða|1.|2.|3.",
            "Nr.|Nafn|Statíf|Öryggi|1.|2.|3.",
            "Nr.|Nafn|1.|2.|3.",
        ]);
    }

    [Fact]
    public void ListsTheRowsByTheSheetsOwnOpener_WithTheRackSettings_AndMarksTheWithdrawn()
    {
        // Arrange
        RackSettings settings = RackSettings.None with { SquatRackHeight = 14, SquatRackPosition = SquatRackPosition.In };
        PlatformSessionLifter[] lifters =
        [
            SessionLifter(1, 1, "Án", squat: null),
            SessionLifter(2, 2, "Þung", squat: 120m),
            SessionLifter(3, 3, "Létt", settings, squat: 90m, withdrawn: true),
        ];
        _api.Current = SheetState(new PlatformPosition(1, 1, Discipline.Squat, 1), new PlatformSessionGroup(1, lifters));

        // Act
        IRenderedComponent<PlatformOperatorPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".op-print").Count.ShouldBe(3), Patience);
        IElement[] rows = [.. cut.FindAll(".op-print")[0].QuerySelectorAll("tbody tr")];
        rows.Select(r => Cells(r)[1]).ShouldBe(["Létt hætt", "Þung", "Án"]);
        Cells(rows[0]).ShouldBe(["3", "Létt hætt", "14", "Inn", "90,0", string.Empty, string.Empty]);
        cut.FindAll(".op-print")[1].QuerySelectorAll("tbody tr").Select(r => Cells(r)[1]).ShouldBe(["Án", "Þung", "Létt hætt"]);
    }

    [Fact]
    public void RendersTheSheetsAgain_ForANewState()
    {
        // Arrange
        _api.Current = State(new PlatformPosition(1, 1, Discipline.Squat, 1));
        IRenderedComponent<PlatformOperatorPage> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".op-print"), Patience);

        // Act
        _api.Push(SheetState(new PlatformPosition(1, 1, Discipline.Squat, 2), new PlatformSessionGroup(1, [SessionLifter(13, 8, "Nýr", squat: 90m)])));

        // Assert
        cut.WaitForAssertion(() => Cells(cut.Find(".op-print tbody tr"))[1].ShouldBe("Nýr"), Patience);
    }

    [Fact]
    public void SendsTheChosenPosition_OnlyWhenTheRackIsSaved()
    {
        // Arrange
        IRenderedComponent<PlatformOperatorPage> cut = RenderWithTheWaitingLiftersDialogOpen();
        cut.FindAll("[role=radio]")[2].Click();
        _api.Posts.ShouldBeEmpty();

        // Act
        cut.FindAll(".op-dialog-rack button").Single(b => b.TextContent == "Vista statíf").Click();

        // Assert
        Eventually.Assert(() => _api.Posts.ShouldHaveSingleItem());
        (string action, string body) = _api.Posts.Single();
        action.ShouldBe($"/meets/{Slug}/platforms/1/corrections/rack");
        JsonSerializer.Deserialize<CorrectRackCommand>(body, JsonSerializerOptions.Web)!.Settings.SquatRackPosition.ShouldBe(SquatRackPosition.LeftIn);
    }

    [Fact]
    public void KeepsAChosenPosition_WhenAStateArrivesWhileTheDialogIsOpen()
    {
        // Arrange
        IRenderedComponent<PlatformOperatorPage> cut = RenderWithTheWaitingLiftersDialogOpen();
        cut.FindAll("[role=radio]")[3].Click();

        // Act
        _api.Push(State(new PlatformPosition(1, 1, Discipline.Squat, 1), table: [LiftingRow(13, "Nýr", [new PlatformAttemptCell(1, 90m, null), new PlatformAttemptCell(2, null, null), new PlatformAttemptCell(3, null, null)])], waiting: WaitingGroup(102.25m)));

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".op-main .op-table tbody b").Select(b => b.TextContent).ShouldBe(["Nýr"]), Patience);
        cut.Find("[role=radio][aria-checked=true] span").TextContent.ShouldBe("Hægri inn");
    }

    [Fact]
    public void ShowsTheBenchFieldsWithoutPictures_WhenTheLiftIsChangedToBenchPress()
    {
        // Arrange
        IRenderedComponent<PlatformOperatorPage> cut = RenderWithTheWaitingLiftersDialogOpen();

        // Act
        cut.Find(".op-dialog-rack-lift select").Change(nameof(Discipline.Bench));

        // Assert
        cut.FindAll("[role=radiogroup]").ShouldHaveSingleItem().GetAttribute("aria-label").ShouldBe("Ályfting");
        cut.FindAll(".op-dialog-rack svg").ShouldBeEmpty();
        cut.FindAll(".op-dialog-rack label").Select(l => l.TextContent).ShouldContain("Öryggi");
    }

    [Theory]
    [InlineData(true, "Já")]
    [InlineData(false, "Nei")]
    public void ShowsTheStoredLiftOff_AsTheChosenOneOfTwo(bool liftOff, string chosen)
    {
        // Act
        IRenderedComponent<PlatformOperatorPage> cut = RenderWithTheLiftingLiftersDialogOpen(Discipline.Bench, RackSettings.None with { BenchLiftOff = liftOff });

        // Assert
        cut.FindAll(LiftOffChoices).Select(l => l.TextContent).ShouldBe(["Já", "Nei"]);
        cut.FindAll(LiftOffChoices).Where(l => l.QuerySelector("input[type=radio]")!.HasAttribute("checked")).ShouldHaveSingleItem().TextContent.ShouldBe(chosen);
        cut.FindAll($"{LiftOffChoices} input").Select(i => i.GetAttribute("name")).Distinct().ShouldHaveSingleItem().ShouldNotBeNullOrEmpty();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SendsTheChosenLiftOffWithTheOtherBenchSettings_WhenTheRackIsSaved(bool chosen)
    {
        // Arrange
        RackSettings stored = new(14, SquatRackPosition.In, "Kalla", 8, 4, 5, "Kubbar", !chosen);
        IRenderedComponent<PlatformOperatorPage> cut = RenderWithTheLiftingLiftersDialogOpen(Discipline.Bench, stored);
        cut.FindAll($"{LiftOffChoices} input")[chosen ? 0 : 1].Change("on");
        _api.Posts.ShouldBeEmpty();

        // Act
        SaveRack(cut);

        // Assert
        Eventually.Assert(() => SentSettings().ShouldBe(stored with { BenchLiftOff = chosen }));
    }

    [Fact]
    public void SendsTheStoredLiftOff_WhenTheSquatSettingsAreSaved()
    {
        // Arrange
        RackSettings stored = RackSettings.None with { SquatRackHeight = 14, SquatRackPosition = SquatRackPosition.In, BenchLiftOff = false };
        IRenderedComponent<PlatformOperatorPage> cut = RenderWithTheLiftingLiftersDialogOpen(Discipline.Squat, stored);
        cut.FindAll(LiftOffChoices).ShouldBeEmpty();
        cut.Find(".op-dialog-rack .op-input").Input("12");

        // Act
        SaveRack(cut);

        // Assert
        Eventually.Assert(() => SentSettings().ShouldBe(stored with { SquatRackHeight = 12 }));
    }

    [Fact]
    public void NamesOnlyTheSettingsThatDiffer_WhenTheRackIsSaved()
    {
        // Arrange
        RackSettings stored = new(14, SquatRackPosition.In, "Kalla", 8, 4, 5, "Kubbar", true);
        IRenderedComponent<PlatformOperatorPage> cut = RenderWithTheLiftingLiftersDialogOpen(Discipline.Bench, stored);
        cut.FindAll(".op-dialog-rack .op-input")[0].Input("9");
        cut.FindAll($"{LiftOffChoices} input")[1].Change("on");

        // Act
        SaveRack(cut);

        // Assert
        Eventually.Assert(() => SentChanges().ShouldBe([RackSetting.BenchRackHeight, RackSetting.BenchLiftOff], ignoreOrder: true));
    }

    [Fact]
    public void SendsNothing_WhenNoSettingDiffers_AndThePositionWasNeverGiven()
    {
        // Arrange
        RackSettings stored = RackSettings.None with { SquatRackHeight = 14 };
        IRenderedComponent<PlatformOperatorPage> cut = RenderWithTheLiftingLiftersDialogOpen(Discipline.Squat, stored);

        // Act
        SaveRack(cut);

        // Assert
        _api.Posts.ShouldBeEmpty();

        // The next save shows that the first was not merely slow.
        cut.Find(".op-dialog-rack .op-input").Input("12");
        SaveRack(cut);
        Eventually.Assert(() => SentChanges().ShouldBe([RackSetting.SquatRackHeight]));
    }

    [Fact]
    public async Task LeavesOutASettingChangedElsewhere_WhileTheDialogWasOpen()
    {
        // Arrange
        RackSettings stored = RackSettings.None with { BenchRackHeight = 8, BenchSafetyHeight = 4 };
        IRenderedComponent<PlatformOperatorPage> cut = RenderWithTheLiftingLiftersDialogOpen(Discipline.Bench, stored);
        _api.Push(State(new PlatformPosition(1, 1, Discipline.Bench, 1), stored with { BenchSafetyHeight = 6 }));
        await cut.WaitForAssertionAsync(() => Cells(cut.Find(".op-print tbody tr"))[3].ShouldBe("6"), Patience);
        await cut.FindAll(".op-dialog-rack .op-input")[0].InputAsync(new ChangeEventArgs { Value = "9" });

        // Act
        SaveRack(cut);

        // Assert
        await Eventually.AssertAsync(() => SentChanges().ShouldBe([RackSetting.BenchRackHeight]));
    }

    [Fact]
    public async Task ComparesTheNextSave_WithWhatWasJustSaved()
    {
        // Arrange
        RackSettings stored = RackSettings.None with { BenchRackHeight = 8, BenchSafetyHeight = 4 };
        IRenderedComponent<PlatformOperatorPage> cut = RenderWithTheLiftingLiftersDialogOpen(Discipline.Bench, stored);
        await cut.FindAll(".op-dialog-rack .op-input")[0].InputAsync(new ChangeEventArgs { Value = "9" });
        SaveRack(cut);
        await Eventually.AssertAsync(() => _api.Posts.Count.ShouldBe(1));
        await cut.WaitForAssertionAsync(() => cut.FindAll(".op-dialog-rack button").Single(b => b.TextContent == "Vista statíf").HasAttribute("disabled").ShouldBeFalse(), Patience);
        await cut.FindAll(".op-dialog-rack .op-input")[1].InputAsync(new ChangeEventArgs { Value = "5" });

        // Act
        SaveRack(cut);

        // Assert
        await Eventually.AssertAsync(() => SentCorrections().Select(c => c.Changed.ShouldHaveSingleItem()).ShouldBe([RackSetting.BenchRackHeight, RackSetting.BenchSafetyHeight]));
    }

    [Fact]
    public void WritesTheBenchSettingsInLowerCaseWithBlocksInCentimetres_UnderTheCurrentLifter()
    {
        // Arrange
        RackSettings settings = RackSettings.None with { BenchRackHeight = 8, BenchSafetyHeight = 4, BenchBlocksCm = 5 };
        _api.Current = State(new PlatformPosition(1, 1, Discipline.Bench, 1), settings);

        // Act
        IRenderedComponent<PlatformOperatorPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".op-current .op-muted").TextContent.ShouldBe("Statíf 8, öryggi 4, blokkir 5 cm"), Patience);
    }

    [Fact]
    public void SavesACorrectionOfAFinishedGroupsAttempt_ForThatLifter()
    {
        // Arrange
        _api.Current = State(position: new PlatformPosition(2, 1, Discipline.Squat, 1));
        IRenderedComponent<PlatformOperatorPage> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".op-others .op-link").HasAttribute("disabled").ShouldBeFalse(), Patience);
        cut.Find(".op-others .op-link").Click();
        cut.FindAll(".op-dialog-attempt input")[1].Input("102,5");

        // Act
        cut.FindAll(".op-dialog-attempt")[1].QuerySelector("button")!.Click();

        // Assert
        Eventually.Assert(() => _api.Posts.ShouldHaveSingleItem());
        (string action, string body) = _api.Posts.Single();
        action.ShouldBe($"/meets/{Slug}/platforms/1/corrections/attempts");
        CorrectAttemptCommand command = JsonSerializer.Deserialize<CorrectAttemptCommand>(body, JsonSerializerOptions.Web)!;
        command.ShouldBe(new CorrectAttemptCommand(11, Discipline.Squat, 2, 102.5m, Good: true));
    }

    [Fact]
    public void KeepsEveryGroupCorrectable_OnceThePlatformIsFinished()
    {
        // Arrange
        _api.Current = State(position: null);

        // Act
        IRenderedComponent<PlatformOperatorPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".op-others .op-link").TextContent.ShouldBe("Breyta"), Patience);
        cut.Find(".op-others .op-link").Click();
        cut.Find(".op-dialog-context").TextContent.ShouldBe("Alda Sif, nr. 4");
        cut.FindAll(".op-dialog-actions button").Select(b => b.TextContent).ShouldBe(["Loka"]);
    }

    [Fact]
    public void ShowsTheMeetBar_WithTheCurrentPlatformMarked_WhileConnecting()
    {
        // Arrange
        _api.Management = new MeetManagement(false, true, true, [1, 2], false, false);
        _api.HoldStream(1);

        // Act
        IRenderedComponent<PlatformOperatorPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll("nav.meet-bar a").Select(a => a.TextContent).ShouldBe(["Mótssíða", "Holl og tímar", "Vigtun", "Statíf", "Pallur 1", "Pallur 2"]), Patience);
        cut.Find("nav.meet-bar a[aria-current='page']").TextContent.ShouldBe("Pallur 1");
        cut.Find(".op-muted").TextContent.ShouldBe("Tengist palli...");
    }

    [Fact]
    public void ShowsTheMeetBarWithOnlyTheMeetPage_AndNoLinkBack_OnARefusal()
    {
        // Arrange
        _api.Refusal = (HttpStatusCode.Conflict, ErrorCodes.PlatformsMeetNotOngoing);
        _api.Management = new MeetManagement(false, false, false, [], false, false);

        // Act
        IRenderedComponent<PlatformOperatorPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".op-refused"), Patience);
        Eventually.Assert(() => _api.ManagementReads.ShouldBe(1));
        cut.FindAll("nav.meet-bar a").Select(a => (a.TextContent, a.GetAttribute("href"))).ShouldBe([("Mótssíða", $"/meets/{Slug}")]);
        cut.FindAll("a").ShouldNotContain(a => a.TextContent == "Til baka á mótssíðu");
    }

    [Fact]
    public void FollowsPlatform2sStream_AndSendsPressesThere_AfterSwitchingToIt()
    {
        // Arrange
        _api.Management = new MeetManagement(false, true, true, [1, 2], false, false);
        _api.Current = State(new PlatformPosition(1, 1, Discipline.Squat, 1));
        _api.Second = SecondPlatformState();
        IRenderedComponent<PlatformOperatorPage> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".op-name").TextContent.ShouldBe("Bergdís"), Patience);

        // Act
        cut.Render(parameters => parameters.Add(p => p.Number, 2));
        cut.WaitForAssertion(() => cut.Find(".op-name").TextContent.ShouldBe("Dagný"), Patience);
        cut.WaitForAssertion(() => cut.Find(".op-good").HasAttribute("disabled").ShouldBeFalse(), Patience);
        cut.Find(".op-good").Click();

        // Assert
        Eventually.Assert(() => _api.Posts.ShouldHaveSingleItem());
        (string action, string body) = _api.Posts.Single();
        action.ShouldBe($"/meets/{Slug}/platforms/2/marks");
        JsonSerializer.Deserialize<MarkLiftCommand>(body, JsonSerializerOptions.Web).ShouldBe(new MarkLiftCommand(22, Discipline.Bench, 1, Good: true));
        cut.Find(".op-header .op-muted").TextContent.ShouldBe("Pallur 2, holl 3");
        cut.Find("nav.meet-bar a[aria-current='page']").TextContent.ShouldBe("Pallur 2");
    }

    [Fact]
    public void MovesFocusOffTheBar_AfterSwitchingPlatform()
    {
        // Arrange
        BunitJSModuleInterop keys = _context.JSInterop.SetupModule("./Features/Platforms/PlatformOperatorPage.razor.js");
        _api.Current = State(new PlatformPosition(1, 1, Discipline.Squat, 1));
        _api.Second = SecondPlatformState();
        IRenderedComponent<PlatformOperatorPage> cut = Render();
        Eventually.Assert(() => keys.VerifyInvoke("attach"));
        keys.Invocations.Select(i => i.Identifier).ShouldNotContain("leaveBar");

        // Act
        cut.Render(parameters => parameters.Add(p => p.Number, 2));

        // Assert
        cut.WaitForAssertion(() => cut.Find(".op-name").TextContent.ShouldBe("Dagný"), Patience);
        Eventually.Assert(() => keys.VerifyInvoke("leaveBar"));
    }

    [Fact]
    public void DropsPlatform1sError_WhenSwitchingToPlatform2()
    {
        // Arrange
        _api.Current = State(new PlatformPosition(1, 1, Discipline.Squat, 1));
        _api.Second = SecondPlatformState();
        _api.PostAnswer = () => Task.FromResult(Conflict(ErrorCodes.PlatformsNotCurrent));
        IRenderedComponent<PlatformOperatorPage> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".op-good").HasAttribute("disabled").ShouldBeFalse(), Patience);
        cut.Find(".op-good").Click();
        cut.WaitForAssertion(() => cut.Find(".op-error"), Patience);

        // Act
        cut.Render(parameters => parameters.Add(p => p.Number, 2));

        // Assert
        cut.WaitForAssertion(() => cut.Find(".op-name").TextContent.ShouldBe("Dagný"), Patience);
        cut.FindAll(".op-error").ShouldBeEmpty();
    }

    [Fact]
    public void IgnoresALateStateOfPlatform1_AfterSwitchingToPlatform2()
    {
        // Arrange
        _api.Current = State(new PlatformPosition(1, 1, Discipline.Squat, 1));
        _api.Second = SecondPlatformState();
        TaskCompletionSource late = _api.HoldStream(1);
        TaskCompletionSource second = _api.HoldStream(2);
        IRenderedComponent<PlatformOperatorPage> cut = Render();
        Eventually.Assert(() => _api.StreamRequests.ShouldBe([1]));
        cut.Render(parameters => parameters.Add(p => p.Number, 2));

        // Act
        late.SetResult();
        Eventually.Assert(() => _api.StreamRequests.ShouldBe([1, 2]));

        // Assert
        cut.FindAll(".op-name").ShouldBeEmpty();
        cut.Find(".op-muted").TextContent.ShouldBe("Tengist palli...");
        second.SetResult();
        cut.WaitForAssertion(() => cut.Find(".op-name").TextContent.ShouldBe("Dagný"), Patience);
    }

    [Fact]
    public void IgnoresALateAnswerOfPlatform1_AfterSwitchingToPlatform2()
    {
        // Arrange
        _api.Current = State(new PlatformPosition(1, 1, Discipline.Squat, 1));
        _api.Second = SecondPlatformState();
        TaskCompletionSource<HttpResponseMessage> answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _api.PostAnswer = () => answer.Task;
        IRenderedComponent<PlatformOperatorPage> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".op-good").HasAttribute("disabled").ShouldBeFalse(), Patience);
        cut.Find(".op-good").Click();
        Eventually.Assert(() => _api.Posts.ShouldHaveSingleItem());
        cut.Render(parameters => parameters.Add(p => p.Number, 2));
        cut.WaitForAssertion(() => cut.Find(".op-name").TextContent.ShouldBe("Dagný"), Patience);

        // Act
        using HttpResponseMessage refused = Conflict(ErrorCodes.PlatformsNotCurrent);
        answer.SetResult(refused);

        // Assert
        cut.WaitForAssertion(() => cut.Find(".op-good").HasAttribute("disabled").ShouldBeFalse(), Patience);
        cut.FindAll(".op-error").ShouldBeEmpty();
        cut.Find(".op-name").TextContent.ShouldBe("Dagný");
    }

    [Fact]
    public void ShowsOnlyAnUnjudgedWeightOfAnActiveLifterAsAButton_InTheLiftingTable()
    {
        // Arrange
        PlatformTableRow judged = LiftingRow(13, "Dóra", [new PlatformAttemptCell(1, 90m, true), new PlatformAttemptCell(2, 95m, null), new PlatformAttemptCell(3, null, null)]);
        PlatformTableRow skipped = LiftingRow(14, "Edda", [new PlatformAttemptCell(1, 90m, true), new PlatformAttemptCell(2, null, null, Skipped: true), new PlatformAttemptCell(3, null, null)]);
        PlatformTableRow withdrawn = LiftingRow(15, "Fríða", [new PlatformAttemptCell(1, 70m, null), new PlatformAttemptCell(2, null, null), new PlatformAttemptCell(3, null, null)], withdrawn: true);
        _api.Current = State(new PlatformPosition(1, 1, Discipline.Squat, 1), table: [LiftingRow(12, "Bergdís", [new PlatformAttemptCell(1, 80m, null), new PlatformAttemptCell(2, null, null), new PlatformAttemptCell(3, null, null)]), judged, skipped, withdrawn]);

        // Act
        IRenderedComponent<PlatformOperatorPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll("button.op-at-edit").Select(b => b.GetAttribute("aria-label")).ShouldBe(["Breyta 1. tilraun Bergdís, 80,0", "Breyta 2. tilraun Dóra, 95,0"]), Patience);
        cut.FindAll(".op-others button.op-at-edit").ShouldBeEmpty();
    }

    [Fact]
    public void OpensTheWeightAsAField_AndClosesItWithoutSending_OnCancel()
    {
        // Arrange
        _api.Current = State(new PlatformPosition(1, 1, Discipline.Squat, 1));
        IRenderedComponent<PlatformOperatorPage> cut = Render();
        cut.WaitForAssertion(() => cut.Find("button.op-at-edit"), Patience);

        // Act
        cut.Find("button.op-at-edit").Click();

        // Assert
        cut.Find("input[data-table-weight]").GetAttribute("aria-label").ShouldBe("1. tilraun Bergdís");
        cut.Find("input[data-table-weight]").GetAttribute("value").ShouldBe("80,0");
        cut.Find(".op-edit-body .op-muted").TextContent.ShouldBe("Bergdís, 1. tilraun");
        cut.FindAll(".op-edit-actions button").Select(b => b.TextContent).ShouldBe(["Skrá Enter", "Hætta við Esc"]);
        cut.FindAll(".op-edit-actions button")[1].Click();
        cut.FindAll("input[data-table-weight]").ShouldBeEmpty();
        cut.Find("button.op-at-edit");
        _api.Posts.ShouldBeEmpty();
    }

    [Fact]
    public void SendsTheTypedWeight_AndClosesTheField_OnSave()
    {
        // Arrange
        _api.Current = State(new PlatformPosition(1, 1, Discipline.Squat, 1));
        IRenderedComponent<PlatformOperatorPage> cut = Render();
        cut.WaitForAssertion(() => cut.Find("button.op-at-edit"), Patience);
        cut.Find("button.op-at-edit").Click();
        cut.Find("input[data-table-weight]").Input("82,5");

        // Act
        cut.Find(".op-edit-actions button").Click();

        // Assert
        Eventually.Assert(() => _api.Posts.ShouldHaveSingleItem());
        (string action, string body) = _api.Posts.Single();
        action.ShouldBe($"/meets/{Slug}/platforms/1/requested-weights");
        JsonSerializer.Deserialize<RequestWeightCommand>(body, JsonSerializerOptions.Web).ShouldBe(new RequestWeightCommand(12, Discipline.Squat, 1, 82.5m));
        cut.WaitForAssertion(() => cut.FindAll("input[data-table-weight]").ShouldBeEmpty(), Patience);
    }

    [Fact]
    public void SendsNothing_WhenTheSavedWeightIsSavedUnchanged()
    {
        // Arrange
        _api.Current = State(new PlatformPosition(1, 1, Discipline.Squat, 1));
        IRenderedComponent<PlatformOperatorPage> cut = Render();
        cut.WaitForAssertion(() => cut.Find("button.op-at-edit"), Patience);
        cut.Find("button.op-at-edit").Click();

        // Act
        cut.Find(".op-edit-actions button").Click();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll("input[data-table-weight]").ShouldBeEmpty(), Patience);
        _api.Posts.ShouldBeEmpty();
    }

    [Fact]
    public void ShowsTwoDecimalsInTheField_AndOneOnTheButton_AndSendsNothingWhenSavedUntouched()
    {
        // Arrange
        _api.Current = State(new PlatformPosition(1, 1, Discipline.Squat, 1), table: [LiftingRow(12, "Bergdís", [new PlatformAttemptCell(1, 102.25m, null), new PlatformAttemptCell(2, null, null), new PlatformAttemptCell(3, null, null)])]);
        IRenderedComponent<PlatformOperatorPage> cut = Render();
        cut.WaitForAssertion(() => cut.Find("button.op-at-edit").TextContent.ShouldBe("102,3"), Patience);
        cut.Find("button.op-at-edit").GetAttribute("aria-label").ShouldBe("Breyta 1. tilraun Bergdís, 102,3");

        // Act
        cut.Find("button.op-at-edit").Click();
        string shown = cut.Find("input[data-table-weight]").GetAttribute("value")!;
        cut.Find(".op-edit-actions button").Click();

        // Assert
        shown.ShouldBe("102,25");
        cut.WaitForAssertion(() => cut.FindAll("input[data-table-weight]").ShouldBeEmpty(), Patience);
        _api.Posts.ShouldBeEmpty();
    }

    [Fact]
    public void TreatsAWeightTypedAsTheRoundedText_AsAChange()
    {
        // Arrange
        _api.Current = State(new PlatformPosition(1, 1, Discipline.Squat, 1), table: [LiftingRow(12, "Bergdís", [new PlatformAttemptCell(1, 102.25m, null), new PlatformAttemptCell(2, null, null), new PlatformAttemptCell(3, null, null)])]);
        IRenderedComponent<PlatformOperatorPage> cut = Render();
        cut.WaitForAssertion(() => cut.Find("button.op-at-edit"), Patience);
        cut.Find("button.op-at-edit").Click();
        cut.Find("input[data-table-weight]").Input("102,3");

        // Act
        cut.Find(".op-edit-actions button").Click();

        // Assert
        Eventually.Assert(() => _api.Posts.ShouldHaveSingleItem());
        JsonSerializer.Deserialize<RequestWeightCommand>(_api.Posts.Single().Body, JsonSerializerOptions.Web)!.Weight.ShouldBe(102.3m);
    }

    [Fact]
    public void ShowsTheRuleSentence_ThenSendsConfirmed_OnTheSecondSave()
    {
        // Arrange
        _api.Current = State(new PlatformPosition(1, 1, Discipline.Squat, 1));
        _api.PostAnswer = () => Task.FromResult(Conflict(ErrorCodes.PlatformsWeightBreaksRule));
        IRenderedComponent<PlatformOperatorPage> cut = Render();
        cut.WaitForAssertion(() => cut.Find("button.op-at-edit"), Patience);
        cut.Find("button.op-at-edit").Click();
        cut.Find("input[data-table-weight]").Input("81");
        cut.Find(".op-edit-actions button").Click();
        cut.WaitForAssertion(() => cut.Find(".op-edit-body .op-warn").TextContent.ShouldBe(ErrorCodes.PlatformsWeightBreaksRule), Patience);
        cut.Find(".op-edit-actions button").TextContent.ShouldBe("Skrá samt Enter");
        _api.PostAnswer = null;

        // Act
        cut.Find(".op-edit-actions button").Click();

        // Assert
        Eventually.Assert(() => _api.Posts.Count.ShouldBe(2));
        JsonSerializer.Deserialize<RequestWeightCommand>(_api.Posts.Last().Body, JsonSerializerOptions.Web).ShouldBe(new RequestWeightCommand(12, Discipline.Squat, 1, 81m, Confirmed: true));
    }

    [Fact]
    public void KeepsTheTypedTextAndTheWarning_WhenAStateArrives()
    {
        // Arrange
        _api.Current = State(new PlatformPosition(1, 1, Discipline.Squat, 1));
        _api.PostAnswer = () => Task.FromResult(Conflict(ErrorCodes.PlatformsWeightBreaksRule));
        IRenderedComponent<PlatformOperatorPage> cut = Render();
        cut.WaitForAssertion(() => cut.Find("button.op-at-edit"), Patience);
        cut.Find("button.op-at-edit").Click();
        cut.Find("input[data-table-weight]").Input("81");
        cut.Find(".op-edit-actions button").Click();
        cut.WaitForAssertion(() => cut.Find(".op-edit-body .op-warn"), Patience);

        // Act
        _api.Push(State(new PlatformPosition(1, 1, Discipline.Squat, 1), table: [LiftingRow(12, "Bergdís", [new PlatformAttemptCell(1, 80m, null), new PlatformAttemptCell(2, null, null), new PlatformAttemptCell(3, null, null)]), LiftingRow(13, "Nýr", [new PlatformAttemptCell(1, 90m, null), new PlatformAttemptCell(2, null, null), new PlatformAttemptCell(3, null, null)])]));

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".op-table tbody b").Select(b => b.TextContent).ShouldContain("Nýr"), Patience);
        cut.Find("input[data-table-weight]").GetAttribute("value").ShouldBe("81");
        cut.Find(".op-edit-body .op-warn").TextContent.ShouldBe(ErrorCodes.PlatformsWeightBreaksRule);
    }

    [Fact]
    public void ClosesTheField_WhenTheRoundIsJudged()
    {
        // Arrange
        _api.Current = State(new PlatformPosition(1, 1, Discipline.Squat, 1));
        IRenderedComponent<PlatformOperatorPage> cut = Render();
        cut.WaitForAssertion(() => cut.Find("button.op-at-edit"), Patience);
        cut.Find("button.op-at-edit").Click();
        cut.Find("input[data-table-weight]").Input("81");

        // Act
        _api.Push(State(new PlatformPosition(1, 1, Discipline.Squat, 1), table: [LiftingRow(12, "Bergdís", [new PlatformAttemptCell(1, 80m, true), new PlatformAttemptCell(2, null, null), new PlatformAttemptCell(3, null, null)])]));

        // Assert
        cut.WaitForAssertion(() => cut.FindAll("input[data-table-weight]").ShouldBeEmpty(), Patience);
        cut.FindAll(".op-edit").ShouldBeEmpty();
    }

    [Fact]
    public void ShowsAWaitingGroupsOpeners_AsButtons_WithADashForAMissingOne()
    {
        // Arrange
        _api.Current = State(new PlatformPosition(1, 1, Discipline.Squat, 1), waiting: WaitingGroup(null));

        // Act
        IRenderedComponent<PlatformOperatorPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".op-others h3").Select(h => h.TextContent).ShouldBe(["Holl 1, hnébeygja", "Holl 2, hnébeygja"]), Patience);
        IElement button = cut.Find(".op-others button.op-at-edit");
        button.GetAttribute("aria-label").ShouldBe("Breyta opnun Hekla");
        button.TextContent.ShouldBe("–");
        cut.FindAll(".op-others button.op-at-edit").Count.ShouldBe(1);
    }

    [Fact]
    public void OpensAWaitingGroupsOpenerInPlace_ShowingEveryDecimal_AndSendsRoundOne()
    {
        // Arrange
        _api.Current = State(new PlatformPosition(1, 1, Discipline.Squat, 1), waiting: WaitingGroup(102.25m));
        IRenderedComponent<PlatformOperatorPage> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".op-others button.op-at-edit"), Patience);
        cut.Find(".op-others button.op-at-edit").TextContent.ShouldBe("102,3");

        // Act
        cut.Find(".op-others button.op-at-edit").Click();

        // Assert
        IElement field = cut.Find("input[data-table-weight]");
        field.GetAttribute("aria-label").ShouldBe("Opnun Hekla");
        field.GetAttribute("value").ShouldBe("102,25");
        field.Input("105");
        cut.Find(".op-edit-actions button").Click();
        Eventually.Assert(() => _api.Posts.ShouldHaveSingleItem());
        (string action, string body) = _api.Posts.Single();
        action.ShouldBe($"/meets/{Slug}/platforms/1/requested-weights");
        JsonSerializer.Deserialize<RequestWeightCommand>(body, JsonSerializerOptions.Web)!.ShouldBe(new RequestWeightCommand(31, Discipline.Squat, 1, 105m, Confirmed: false));
    }

    [Fact]
    public void ListsTheOpenersInTheDialog_ForALifterInAWaitingGroup_AndSendsTheLaterLift()
    {
        // Arrange
        _api.Current = State(new PlatformPosition(1, 1, Discipline.Squat, 1), waiting: WaitingGroup(102.25m));
        IRenderedComponent<PlatformOperatorPage> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".op-others button.op-at-edit"), Patience);
        cut.FindAll(".op-others .op-link")[1].Click();

        // Act
        cut.Find("input[aria-label='Bekkpressa, opnun']").Input("57,5");
        cut.Find("input[aria-label='Bekkpressa, opnun'] + button").Click();

        // Assert
        cut.FindAll(".op-dialog-heading").Select(h => h.TextContent).ShouldContain("Opnunarþyngdir");
        cut.Find("input[aria-label='Hnébeygja, opnun']").GetAttribute("value").ShouldBe("102,25");
        cut.FindAll(".op-dialog-actions button").Select(b => b.TextContent).ShouldNotContain("Sleppa tilraun");
        Eventually.Assert(() => _api.Posts.ShouldHaveSingleItem());
        JsonSerializer.Deserialize<RequestWeightCommand>(_api.Posts.Single().Body, JsonSerializerOptions.Web)!.ShouldBe(new RequestWeightCommand(31, Discipline.Bench, 1, 57.5m, Confirmed: false));
    }

    [Fact]
    public void SendsNothing_ForAnUnchangedOpener_OrAnEmptyOneWithNoStoredOpener()
    {
        // Arrange
        _api.Current = State(new PlatformPosition(1, 1, Discipline.Squat, 1), waiting: WaitingGroup(null));
        IRenderedComponent<PlatformOperatorPage> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".op-others button.op-at-edit"), Patience);
        cut.FindAll(".op-others .op-link")[1].Click();

        // Act
        for (int i = 0; i < 2; i++)
        {
            cut.FindAll(".op-dialog-opener button")[i].Click();
        }

        // Assert
        _api.Posts.ShouldBeEmpty();
    }

    [Fact]
    public void WarnsInTheDialog_ThenConfirmsAnOpener()
    {
        // Arrange
        _api.Current = State(new PlatformPosition(1, 1, Discipline.Squat, 1), waiting: WaitingGroup(102.25m));
        _api.PostAnswer = () => Task.FromResult(Conflict(ErrorCodes.PlatformsWeightBreaksRule));
        IRenderedComponent<PlatformOperatorPage> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".op-others button.op-at-edit"), Patience);
        cut.FindAll(".op-others .op-link")[1].Click();
        cut.Find("input[aria-label='Bekkpressa, opnun']").Input("57,5");
        cut.Find("input[aria-label='Bekkpressa, opnun'] + button").Click();
        cut.WaitForAssertion(() => cut.Find(".op-dialog-opener .op-warn"), Patience);
        cut.Find("input[aria-label='Bekkpressa, opnun'] + button").TextContent.ShouldBe("Skrá samt");

        // Act
        cut.Find("input[aria-label='Bekkpressa, opnun'] + button").Click();

        // Assert
        Eventually.Assert(() => _api.Posts.Count.ShouldBe(2));
        JsonSerializer.Deserialize<RequestWeightCommand>(_api.Posts.Last().Body, JsonSerializerOptions.Web)!.Confirmed.ShouldBeTrue();
    }

    [Fact]
    public void ShowsAStoredWeightWithEveryDecimal_InTheDialog_AndKeepsItOnVista()
    {
        // Arrange
        PlatformTableRow row = new(41, 5, "Þóra", [new PlatformAttemptCell(1, 102.25m, true), new PlatformAttemptCell(2, null, null), new PlatformAttemptCell(3, null, null)], RackSettings.None, Withdrawn: false, [new PlatformMarkedAttempt(Discipline.Squat, 1, 102.25m, true)], []);
        _api.Current = State(new PlatformPosition(2, 1, Discipline.Squat, 1), waiting: new PlatformOtherGroup(2, 1, Discipline.Squat, [row]));
        IRenderedComponent<PlatformOperatorPage> cut = Render();
        cut.WaitForAssertion(() => cut.FindAll(".op-others .op-link").Count.ShouldBe(2), Patience);
        cut.FindAll(".op-others .op-link")[1].Click();
        cut.Find("input[aria-label='Þyngd 1. tilraunar']").GetAttribute("value").ShouldBe("102,25");

        // Act
        cut.Find(".op-dialog-attempt button").Click();

        // Assert
        Eventually.Assert(() => _api.Posts.ShouldHaveSingleItem());
        JsonSerializer.Deserialize<CorrectAttemptCommand>(_api.Posts.Single().Body, JsonSerializerOptions.Web)!.Weight.ShouldBe(102.25m);
    }

    [Fact]
    public async Task ShowsTheReason_WhenEnterSavesAnAttemptWeightOfZeroInTheDialog()
    {
        // Arrange
        PlatformTableRow row = new(41, 5, "Þóra", [new PlatformAttemptCell(1, 100m, true), new PlatformAttemptCell(2, null, null), new PlatformAttemptCell(3, null, null)], RackSettings.None, Withdrawn: false, [new PlatformMarkedAttempt(Discipline.Squat, 1, 100m, true)], []);
        _api.Current = State(new PlatformPosition(2, 1, Discipline.Squat, 1), waiting: new PlatformOtherGroup(2, 1, Discipline.Squat, [row]));
        IRenderedComponent<PlatformOperatorPage> cut = Render();
        await cut.WaitForAssertionAsync(() => cut.FindAll(".op-others .op-link").Count.ShouldBe(2), Patience);
        await cut.FindAll(".op-others .op-link")[1].ClickAsync();
        string key = cut.Find("input[aria-label='Þyngd 1. tilraunar']").GetAttribute("data-dialog-weight")!;

        // Act
        await cut.InvokeAsync(() => cut.Instance.SaveDialogWeightAsync(key, "0"));

        // Assert
        cut.Find("dialog .op-warn").TextContent.ShouldBe("Þyngdin verður að vera tala hærri en núll.");
        _api.Posts.ShouldBeEmpty();
    }

    [Fact]
    public void ShowsTheReason_AndSendsNothing_WhenAStoredOpenerIsClearedInTheDialog()
    {
        // Arrange
        IRenderedComponent<PlatformOperatorPage> cut = RenderWithTheWaitingLiftersDialogOpen();
        cut.Find("input[aria-label='Bekkpressa, opnun']").Input(string.Empty);

        // Act
        cut.Find("input[aria-label='Bekkpressa, opnun'] + button").Click();

        // Assert
        cut.Find("dialog .op-warn").TextContent.ShouldBe("Þyngdin verður að vera tala hærri en núll.");
        _api.Posts.ShouldBeEmpty();
    }

    [Fact]
    public async Task DropsTheReason_WhenEnterSavesTheStoredOpenerTypedAgain()
    {
        // Arrange
        IRenderedComponent<PlatformOperatorPage> cut = RenderWithTheWaitingLiftersDialogOpen();
        string key = cut.Find("input[aria-label='Bekkpressa, opnun']").GetAttribute("data-dialog-weight")!;
        await cut.InvokeAsync(() => cut.Instance.SaveDialogWeightAsync(key, string.Empty));
        cut.FindAll("dialog .op-warn").Count.ShouldBe(1);

        // Act
        await cut.InvokeAsync(() => cut.Instance.SaveDialogWeightAsync(key, "55"));

        // Assert
        cut.FindAll("dialog .op-warn").ShouldBeEmpty();
        _api.Posts.ShouldBeEmpty();
    }

    [Fact]
    public void DropsAnOpenersWarning_WhenTheDialogCloses()
    {
        // Arrange
        _api.PostAnswer = () => Task.FromResult(Conflict(ErrorCodes.PlatformsWeightBreaksRule));
        IRenderedComponent<PlatformOperatorPage> cut = RenderWithTheWaitingLiftersDialogOpen();
        cut.Find("input[aria-label='Hnébeygja, opnun']").Input("105");
        cut.Find("input[aria-label='Hnébeygja, opnun'] + button").Click();
        cut.WaitForAssertion(() => cut.Find(".op-dialog-opener .op-warn"), Patience);
        cut.FindAll(".op-dialog-actions button").Single(b => b.TextContent == "Loka").Click();

        // Act
        cut.Find(".op-others button.op-at-edit").Click();

        // Assert
        cut.FindAll(".op-edit-body .op-warn").ShouldBeEmpty();
        cut.Find(".op-edit-actions button").TextContent.ShouldBe("Skrá Enter");
    }

    [Fact]
    public void ClosesAnOpenTableField_WhenTheDialogOpens()
    {
        // Arrange
        _api.Current = State(new PlatformPosition(1, 1, Discipline.Squat, 1), waiting: WaitingGroup(102.25m));
        IRenderedComponent<PlatformOperatorPage> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".op-others button.op-at-edit"), Patience);
        cut.Find(".op-others button.op-at-edit").Click();
        cut.Find("input[data-table-weight]").Input("105");

        // Act
        cut.FindAll(".op-others .op-link")[1].Click();

        // Assert
        cut.FindAll("input[data-table-weight]").ShouldBeEmpty();
        cut.Find("input[aria-label='Hnébeygja, opnun']").GetAttribute("value").ShouldBe("102,25");
    }

    [Fact]
    public void MovesAMissingOpenersTypedText_ToItsCard_WhenTheWaitingGroupStartsLifting()
    {
        // Arrange
        PlatformOtherGroup waiting = WaitingGroup(null);
        _api.Current = State(new PlatformPosition(1, 1, Discipline.Squat, 1), waiting: waiting);
        IRenderedComponent<PlatformOperatorPage> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".op-others button.op-at-edit"), Patience);
        cut.Find(".op-others button.op-at-edit").Click();
        cut.Find("input[data-table-weight]").Input("95");
        PlatformState started = State(new PlatformPosition(2, 1, Discipline.Squat, 1), table: [.. waiting.Rows])
            with { MissingOpeners = [new MissingOpener(31, "Hekla", 1)] };

        // Act
        _api.Push(started);

        // Assert
        cut.WaitForAssertion(() => cut.Find(".op-next input[aria-label='Opnun Hekla']").GetAttribute("value").ShouldBe("95"), Patience);
        cut.FindAll("input[data-table-weight]").ShouldBeEmpty();
    }

    [Theory]
    [InlineData(100.0, true, "2. tilraun, 100,0 var gild")]
    [InlineData(100.0, false, "2. tilraun, 100,0 var ógild")]
    [InlineData(100.0, null, "2. tilraun, 100,0 var sleppt")]
    [InlineData(null, null, "2. tilraun, 1. tilraun var sleppt")]
    public void SaysHowTheLastRoundWent_OnTheNextWeightCard(double? lastWeight, bool? lastGood, string line)
    {
        // Arrange
        _api.Current = State(new PlatformPosition(1, 1, Discipline.Squat, 1)) with { PendingWeights = [Pending(2, (decimal?)lastWeight, lastGood)] };

        // Act
        IRenderedComponent<PlatformOperatorPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find("section[aria-label='Næsta þyngd'] .op-sm").TextContent.ShouldBe(line), Patience);
    }

    [Theory]
    [InlineData(100.0, "100,0")]
    [InlineData(null, "")]
    public void HoldsTheGivenWeight_InTheNextWeightFieldAfterASkip(double? weight, string value)
    {
        // Arrange
        _api.Current = State(new PlatformPosition(1, 1, Discipline.Squat, 1)) with { PendingWeights = [Pending(2, (decimal?)weight, lastGood: null)] };

        // Act
        IRenderedComponent<PlatformOperatorPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => (cut.Find("input[aria-label='Næsta þyngd Bergdís']").GetAttribute("value") ?? string.Empty).ShouldBe(value), Patience);
    }

    [Theory]
    [InlineData((short)1, "Vantar opnun", "Hekla: vantar opnun", "Opnun Hekla")]
    [InlineData((short)2, "Vantar þyngd", "Hekla: vantar þyngd í 2. tilraun", "Þyngd Hekla")]
    [InlineData((short)3, "Vantar þyngd", "Hekla: vantar þyngd í 3. tilraun", "Þyngd Hekla")]
    public void NamesTheMissingWeight_ByTheRoundTheLifterIsDueIn(short round, string section, string text, string field)
    {
        // Arrange
        _api.Current = State(new PlatformPosition(1, 1, Discipline.Squat, round)) with { MissingOpeners = [new MissingOpener(31, "Hekla", round)] };

        // Act
        IRenderedComponent<PlatformOperatorPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find($"section[aria-label='{section}'] div").TextContent.ShouldBe(text), Patience);
        cut.Find($"section[aria-label='{section}'] input").GetAttribute("aria-label").ShouldBe(field);
    }

    [Fact]
    public void SavesAMissingWeight_ToTheRoundTheLifterIsDueIn()
    {
        // Arrange
        _api.Current = State(new PlatformPosition(1, 1, Discipline.Squat, 2)) with { MissingOpeners = [new MissingOpener(31, "Hekla", 2)] };
        IRenderedComponent<PlatformOperatorPage> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".op-next input").HasAttribute("disabled").ShouldBeFalse(), Patience);
        cut.Find(".op-next input").Input("95");

        // Act
        cut.Find(".op-next button").Click();

        // Assert
        Eventually.Assert(() => _api.Posts.ShouldHaveSingleItem());
        JsonSerializer.Deserialize<RequestWeightCommand>(_api.Posts.Single().Body, JsonSerializerOptions.Web)
            .ShouldBe(new RequestWeightCommand(31, Discipline.Squat, 2, 95m, Confirmed: false));
    }

    [Theory]
    [InlineData((short)1, "Enginn keppandi með þyngd í þessari umferð. Skráðu opnun þeirra sem vantar hana.")]
    [InlineData((short)2, "Enginn keppandi með þyngd í þessari umferð. Skráðu þyngd þeirra sem vantar hana.")]
    [InlineData((short)3, "Enginn keppandi með þyngd í þessari umferð. Skráðu þyngd þeirra sem vantar hana.")]
    public void SaysWhatToType_WhenNobodyInTheRoundHasAWeight(short round, string text)
    {
        // Arrange
        _api.Current = State(new PlatformPosition(1, 1, Discipline.Squat, round)) with { Current = null };

        // Act
        IRenderedComponent<PlatformOperatorPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".op-current p").TextContent.ShouldBe(text), Patience);
    }

    [Fact]
    public void KeepsTheTypedWeight_WhenTheLifterMovesFromThePendingToTheMissingCard()
    {
        // Arrange
        _api.Current = State(new PlatformPosition(1, 1, Discipline.Squat, 1)) with { PendingWeights = [Pending(2, lastWeight: null, lastGood: null)] };
        IRenderedComponent<PlatformOperatorPage> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".op-next input").HasAttribute("disabled").ShouldBeFalse(), Patience);
        cut.Find(".op-next input").Input("95");

        // Act
        _api.Push(State(new PlatformPosition(1, 1, Discipline.Squat, 2)) with { MissingOpeners = [new MissingOpener(12, "Bergdís", 2)] });

        // Assert
        cut.WaitForAssertion(() => cut.Find("input[aria-label='Þyngd Bergdís']").GetAttribute("value").ShouldBe("95"), Patience);
    }

    [Theory]
    [InlineData((short)1, "12:1:2")]
    [InlineData((short)2, "12:1:3")]
    public void FocusesTheNextRoundsField_AfterASkip(short round, string key)
    {
        // Arrange
        BunitJSModuleInterop keys = SetupKeys();
        IRenderedComponent<PlatformOperatorPage> cut = RenderWithTheSkipDialogOpen(round);
        ClickSkip(cut);

        // Act
        _api.Push(SkippedState(round) with { PendingWeights = [Pending((short)(round + 1), 80m, lastGood: null)] });

        // Assert
        Eventually.Assert(() => FocusedFields(keys).ShouldBe([key]));
    }

    [Fact]
    public void FocusesTheMissingCardsField_AfterASkip()
    {
        // Arrange
        BunitJSModuleInterop keys = SetupKeys();
        IRenderedComponent<PlatformOperatorPage> cut = RenderWithTheSkipDialogOpen(1);
        ClickSkip(cut);

        // Act
        _api.Push(SkippedState(1) with { Position = new PlatformPosition(1, 1, Discipline.Squat, 2), MissingOpeners = [new MissingOpener(12, "Bergdís", 2)] });

        // Assert
        Eventually.Assert(() => FocusedFields(keys).ShouldBe(["12:1:2"]));
    }

    [Fact]
    public void FocusesTheFieldAfterASkip_OnlyOnceTheDialogHasClosed()
    {
        // Arrange
        BunitJSModuleInterop keys = SetupKeys();
        JSRuntimeInvocationHandler close = _context.JSInterop.SetupVoid("Kraftresults.closeDialog", "op-correct");
        IRenderedComponent<PlatformOperatorPage> cut = RenderWithTheSkipDialogOpen(1);
        ClickSkip(cut);
        Eventually.Assert(() => close.VerifyInvoke("Kraftresults.closeDialog"));
        _api.Push(SkippedState(1) with { PendingWeights = [Pending(2, 80m, lastGood: null)] });
        cut.WaitForAssertion(() => cut.Find(".op-next input"), Patience);
        FocusedFields(keys).ShouldBeEmpty();

        // Act
        close.SetVoidResult();

        // Assert
        Eventually.Assert(() => FocusedFields(keys).ShouldBe(["12:1:2"]));
    }

    [Fact]
    public void LeavesAnEarlierRoundsFieldAlone_AfterASkip()
    {
        // Arrange
        BunitJSModuleInterop keys = SetupKeys();
        IRenderedComponent<PlatformOperatorPage> cut = RenderWithTheSkipDialogOpen(2, Pending(2, 75m, lastGood: true));

        // Act
        ClickSkip(cut);
        _api.Push(SkippedState(2) with { PendingWeights = [Pending(3, 80m, lastGood: null)] });

        // Assert
        Eventually.Assert(() => FocusedFields(keys).ShouldBe(["12:1:3"]));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DropsTheFocusRequest_WhenTheSkipOpensNoField(bool stillInTheTable)
    {
        // Arrange
        BunitJSModuleInterop keys = SetupKeys();
        IRenderedComponent<PlatformOperatorPage> cut = RenderWithTheSkipDialogOpen(1);
        ClickSkip(cut);
        PlatformState skipped = SkippedState(1);
        _api.Push(stillInTheTable ? skipped : skipped with { Table = [], MeetTitle = "Gone" });
        cut.WaitForAssertion(() => cut.FindAll(".op-at--skipped").Count.ShouldBe(stillInTheTable ? 1 : 0), Patience);
        cut.WaitForAssertion(() => cut.FindAll("tr.op-row--current").Count.ShouldBe(stillInTheTable ? 1 : 0), Patience);

        // Act
        _api.Push(skipped with { PendingWeights = [Pending(2, 80m, lastGood: null)] });

        // Assert
        cut.WaitForAssertion(() => cut.Find(".op-next input"), Patience);
        FocusedFields(keys).ShouldBeEmpty();
    }

    [Fact]
    public void AsksForNoFocus_AfterASkipInRoundThree()
    {
        // Arrange
        BunitJSModuleInterop keys = SetupKeys();
        IRenderedComponent<PlatformOperatorPage> cut = RenderWithTheSkipDialogOpen(3);

        // Act
        ClickSkip(cut);
        _api.Push(SkippedState(3) with { PendingWeights = [Pending(4, 80m, lastGood: null)] });

        // Assert
        cut.WaitForAssertion(() => cut.Find(".op-next input"), Patience);
        FocusedFields(keys).ShouldBeEmpty();
    }

    [Theory]
    [InlineData(PlatformWaitKind.Break, null, "Hlé, bekkpressa hefst eftir", "9:42", "Opnunarþyngdir holls 3 læsast eftir 6:42")]
    [InlineData(PlatformWaitKind.BeforeSession, 2, "Mótshluti 2, keppni hefst kl.", "16:00", "Opnunarþyngdir holls 3 læsast kl. 15:57")]
    [InlineData(PlatformWaitKind.BeforeSession, null, "Keppni hefst kl.", "16:00", "Opnunarþyngdir holls 3 læsast kl. 15:57")]
    public void ShowsTheWaitAndTheOpenerDeadline_AboveTheCurrentLifter_WithTheButtonsEnabled(PlatformWaitKind kind, int? session, string heading, string time, string deadline)
    {
        // Arrange
        _api.Current = State(new PlatformPosition(3, 1, Discipline.Bench, 1)) with { Wait = Wait(kind, session) };

        // Act
        IRenderedComponent<PlatformOperatorPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".op-wait-what").TextContent.ShouldBe(heading), Patience);
        cut.Find(".op-wait-time").TextContent.ShouldBe(time);
        cut.Find(".op-wait-lock").TextContent.ShouldBe(deadline);
        cut.Find(".op-main > :first-child").ClassList.ShouldContain("op-wait");
        cut.FindAll(".op-actions button").ShouldAllBe(b => !b.HasAttribute("disabled"));
        cut.FindAll(".op-print .op-wait").ShouldBeEmpty();
    }

    [Fact]
    public void SaysTheOpenersAreLocked_OnceTheDeadlineHasPassed()
    {
        // Arrange
        _api.Current = State(new PlatformPosition(3, 1, Discipline.Bench, 1)) with { Wait = Wait(PlatformWaitKind.Break, null) };
        IRenderedComponent<PlatformOperatorPage> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".op-wait-what"), Patience);

        // Act
        ((ManualTimeProvider)_context.Services.GetRequiredService<TimeProvider>()).Advance(TimeSpan.FromSeconds(403));

        // Assert
        cut.WaitForAssertion(() => cut.Find(".op-wait-lock").TextContent.ShouldBe("Opnunarþyngdir holls 3 eru læstar"), Patience);
    }

    [Fact]
    public void DropsTheWait_WhenTheTimeRunsOut()
    {
        // Arrange
        _api.Current = State(new PlatformPosition(3, 1, Discipline.Bench, 1)) with { Wait = Wait(PlatformWaitKind.Break, null) };
        IRenderedComponent<PlatformOperatorPage> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".op-wait-what"), Patience);

        // Act
        ((ManualTimeProvider)_context.Services.GetRequiredService<TimeProvider>()).Advance(TimeSpan.FromSeconds(582));

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".op-wait").ShouldBeEmpty(), Patience);
        cut.Find(".op-current .op-name").TextContent.ShouldBe("Bergdís");
    }

    [Theory]
    [InlineData(true, "Mótshluti 2, keppni hefst um")]
    [InlineData(false, "Mótshluti 2, keppni hefst kl.")]
    public void ShowsTheMovedAndTheAnnouncedStart_DuringTheWaitBeforeASession(bool isEstimate, string heading)
    {
        // Arrange
        PlatformWait wait = Wait(PlatformWaitKind.BeforeSession, 2);
        _api.Current = State(new PlatformPosition(3, 2, Discipline.Squat, 1)) with
        {
            Wait = wait with { Until = wait.Until.AddMinutes(35), OpenersLockAt = wait.OpenersLockAt.AddMinutes(35), AnnouncedStart = wait.Until, IsEstimate = isEstimate },
        };

        // Act
        IRenderedComponent<PlatformOperatorPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".op-wait-what").TextContent.ShouldBe(heading), Patience);
        cut.Find(".op-wait-time").TextContent.ShouldBe("16:35");
        cut.Find(".op-wait-was").TextContent.ShouldBe("átti að hefjast 16:00");
        cut.Find(".op-wait-lock").TextContent.ShouldBe("Opnunarþyngdir holls 3 læsast kl. 16:32");
    }

    [Theory]
    [InlineData("good")]
    [InlineData("bad")]
    public async Task PostsNoMark_ForAMarkKey_WithoutAClock(string action)
    {
        // Arrange
        IRenderedComponent<PlatformOperatorPage> cut = RenderReadyToMark(clock: null);

        // Act
        await cut.InvokeAsync(() => cut.Instance.PressAsync(action));

        // Assert
        _api.Posts.ShouldBeEmpty();
        cut.FindAll(".op-error").ShouldBeEmpty();
    }

    [Theory]
    [InlineData("good", true, false)]
    [InlineData("good", true, true)]
    [InlineData("bad", false, false)]
    [InlineData("bad", false, true)]
    public async Task PostsTheMark_ForAMarkKey_WithAClock(string action, bool good, bool stopped)
    {
        // Arrange
        IRenderedComponent<PlatformOperatorPage> cut = RenderReadyToMark(Clock(stopped));

        // Act
        await cut.InvokeAsync(() => cut.Instance.PressAsync(action));

        // Assert
        ShouldHavePostedMark(good);
    }

    [Theory]
    [InlineData(".op-good", true)]
    [InlineData(".op-bad", false)]
    public void PostsTheMark_ForAMarkButton_WithoutAClock(string button, bool good)
    {
        // Arrange
        IRenderedComponent<PlatformOperatorPage> cut = RenderReadyToMark(clock: null);

        // Act
        cut.Find(button).Click();

        // Assert
        Eventually.Assert(() => ShouldHavePostedMark(good));
    }

    [Theory]
    [InlineData(".op-good", 13, Discipline.Squat, 1)]
    [InlineData(".op-bad", 13, Discipline.Squat, 1)]
    [InlineData(".op-good", 12, Discipline.Bench, 1)]
    [InlineData(".op-good", 12, Discipline.Squat, 2)]
    public void IgnoresAMarkButton_LessThanASecondAfterTheAttemptChanged(string button, int lifter, Discipline lift, short round)
    {
        // Arrange
        IRenderedComponent<PlatformOperatorPage> cut = RenderReadyToMark(clock: null);
        _time.Advance(TimeSpan.FromSeconds(10));
        Receive(cut, Attempt(lifter, lift, round));
        _time.Advance(TimeSpan.FromMilliseconds(999));
        string before = cut.Markup;

        // Act
        cut.Find(button).Click();

        // Assert
        _api.Posts.ShouldBeEmpty();
        cut.MarkupMatches(before);
    }

    [Theory]
    [InlineData(".op-good", true)]
    [InlineData(".op-bad", false)]
    public void PostsTheMark_ForAMarkButton_ASecondAfterTheAttemptChanged(string button, bool good)
    {
        // Arrange
        IRenderedComponent<PlatformOperatorPage> cut = RenderReadyToMark(clock: null);
        Receive(cut, Attempt(13, Discipline.Squat, 1));
        _time.Advance(TimeSpan.FromSeconds(1));

        // Act
        cut.Find(button).Click();

        // Assert
        Eventually.Assert(() => ShouldHavePostedMark(good, lifter: 13));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PostsTheMarkAtOnce_AfterTheAttemptChanged_WithAClock(bool stopped)
    {
        // Arrange
        IRenderedComponent<PlatformOperatorPage> cut = RenderReadyToMark(clock: null);
        Receive(cut, Attempt(13, Discipline.Squat, 1) with { Clock = Clock(stopped) });

        // Act
        cut.Find(".op-good").Click();

        // Assert
        Eventually.Assert(() => ShouldHavePostedMark(good: true, lifter: 13));
    }

    [Fact]
    public void IgnoresASecondClick_ThatArrivesAfterTheNextLifter()
    {
        // Arrange
        IRenderedComponent<PlatformOperatorPage> cut = RenderReadyToMark(clock: null);
        cut.Find(".op-good").Click();
        Eventually.Assert(() => _api.Posts.ShouldHaveSingleItem());
        Receive(cut, Attempt(13, Discipline.Squat, 1));
        cut.WaitForAssertion(() => cut.Find(".op-good").HasAttribute("disabled").ShouldBeFalse(), Patience);

        // Act
        cut.Find(".op-good").Click();

        // Assert
        ShouldHavePostedMark(good: true);
    }

    [Fact]
    public void IgnoresAMarkButton_RightAfterALifterAppears_WhereNoneWasCurrent()
    {
        // Arrange
        _api.Current = State(new PlatformPosition(1, 1, Discipline.Squat, 1)) with { Current = null };
        IRenderedComponent<PlatformOperatorPage> cut = Render();
        cut.WaitForAssertion(() => cut.FindAll(".op-table").ShouldNotBeEmpty(), Patience);
        cut.FindAll(".op-good").ShouldBeEmpty();
        Receive(cut, Attempt(12, Discipline.Squat, 1));

        // Act
        cut.Find(".op-good").Click();

        // Assert
        _api.Posts.ShouldBeEmpty();
    }

    [Fact]
    public void CountsTheSecondFromTheChange_NotFromALaterStateOfTheSameAttempt()
    {
        // Arrange
        IRenderedComponent<PlatformOperatorPage> cut = RenderReadyToMark(clock: null);
        Receive(cut, Attempt(13, Discipline.Squat, 1));
        _time.Advance(TimeSpan.FromMilliseconds(600));
        Receive(cut, Attempt(13, Discipline.Squat, 1));
        _time.Advance(TimeSpan.FromMilliseconds(400));

        // Act
        cut.Find(".op-good").Click();

        // Assert
        Eventually.Assert(() => ShouldHavePostedMark(good: true, lifter: 13));
    }

    [Fact]
    public void KeepsTheMarkButtonsAsTheyWere_RightAfterTheAttemptChanged()
    {
        // Arrange
        IRenderedComponent<PlatformOperatorPage> cut = RenderReadyToMark(clock: null);
        List<(string Text, string? Class, bool Disabled)> before = MarkButtons(cut);

        // Act
        Receive(cut, Attempt(13, Discipline.Squat, 1));

        // Assert
        MarkButtons(cut).ShouldBe(before);
    }

    [Fact]
    public void ShowsTheUsualError_AndEnablesTheButtons_WhenADecisionIsNotAnsweredInTime()
    {
        // Arrange
        TimeSpan limit = TimeSpan.FromSeconds(30);
        using RequestTimeoutMessageHandler handler = new(limit, _time) { InnerHandler = _api };
        using HttpClient client = new(handler) { BaseAddress = new Uri("https://api.example.com"), Timeout = Timeout.InfiniteTimeSpan };
        _context.Services.AddSingleton(client);
        _api.NeverAnswersPosts = true;
        IRenderedComponent<PlatformOperatorPage> cut = RenderReadyToMark(clock: null);
        cut.Find(".op-good").Click();
        Eventually.Assert(() => _api.Posts.ShouldHaveSingleItem());
        cut.Find(".op-good").HasAttribute("disabled").ShouldBeTrue();

        // Act
        _time.Advance(limit);

        // Assert
        cut.WaitForAssertion(() => cut.Find(".op-error").TextContent.ShouldBe("Ekki tókst að skrá. Reyndu aftur."), Patience);
        cut.FindAll(".op-good, .op-bad").Select(b => b.HasAttribute("disabled")).ShouldBe([false, false]);
    }

    [Fact]
    public void HidesTheMarkKeysLetters_WithoutAClock()
    {
        // Arrange & Act
        IRenderedComponent<PlatformOperatorPage> cut = RenderReadyToMark(clock: null);

        // Assert
        cut.FindAll(".op-good kbd, .op-bad kbd").Select(k => k.ClassList.Contains("op-key--off")).ShouldBe([true, true]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ShowsTheMarkKeysLetters_WithAClock(bool stopped)
    {
        // Arrange & Act
        IRenderedComponent<PlatformOperatorPage> cut = RenderReadyToMark(Clock(stopped));

        // Assert
        cut.FindAll(".op-good kbd, .op-bad kbd").Select(k => k.ClassList.Contains("op-key--off")).ShouldBe([false, false]);
    }

    [Theory]
    [InlineData(PlatformActionKind.Mark, 2, 200.0, true, "Gild, Jón 200,0")]
    [InlineData(PlatformActionKind.Mark, 1, 202.25, false, "Ógild, Jón 202,3")]
    [InlineData(PlatformActionKind.Weight, 1, 102.5, null, "Opnun, Jón 102,5")]
    [InlineData(PlatformActionKind.Weight, 2, 102.5, null, "Þyngd, Jón 102,5")]
    [InlineData(PlatformActionKind.Weight, 3, 102.5, null, "Þyngd, Jón 102,5")]
    [InlineData(PlatformActionKind.BarReady, 1, null, null, "Stöng tilbúin, Jón")]
    [InlineData(PlatformActionKind.LiftStarted, 1, null, null, "Lyfta hafin, Jón")]
    [InlineData(PlatformActionKind.Skip, 1, null, null, "Sleppa tilraun, Jón")]
    [InlineData(PlatformActionKind.Withdraw, null, null, null, "Hættir keppni, Jón")]
    [InlineData(PlatformActionKind.Resume, null, null, null, "Heldur áfram keppni, Jón")]
    [InlineData(PlatformActionKind.ExtraAttempt, 1, null, null, "Aukatilraun, Jón")]
    [InlineData(PlatformActionKind.CorrectAttempt, 1, 105.0, true, "Breytt tilraun, Jón 105,0")]
    [InlineData(PlatformActionKind.CorrectRack, null, null, null, "Statíf, Jón")]
    public void NamesTheActionTheUndoButtonTakesBack(PlatformActionKind kind, int? round, double? weight, bool? good, string label)
    {
        // Arrange & Act
        IRenderedComponent<PlatformOperatorPage> cut = RenderWithUndo(new PlatformUndoAction(7, kind, "Jón", (short?)round, (decimal?)weight, good));

        // Assert
        IElement button = cut.Find(".op-undo");
        button.QuerySelector(".op-undo-label")!.TextContent.ShouldBe($"Afturkalla: {label}");
        button.QuerySelector(".op-undo-name")!.TextContent.ShouldBe("Jón");
        button.GetAttribute("title").ShouldBe($"Afturkalla: {label}");
        button.HasAttribute("disabled").ShouldBeFalse();
    }

    [Fact]
    public async Task DisablesTheUndoButton_AndSendsNothingForTheKey_WithNothingToUndo()
    {
        // Arrange
        IRenderedComponent<PlatformOperatorPage> cut = RenderWithUndo(null);

        // Act
        await cut.InvokeAsync(() => cut.Instance.PressAsync("undo"));

        // Assert
        cut.Find(".op-undo-label").TextContent.ShouldBe("Afturkalla");
        cut.Find(".op-undo").HasAttribute("disabled").ShouldBeTrue();
        _api.Posts.ShouldBeEmpty();
    }

    [Fact]
    public void SendsTheShownActionsId_ForTheUndoButton()
    {
        // Arrange
        IRenderedComponent<PlatformOperatorPage> cut = RenderWithUndo(Undoable(7));

        // Act
        cut.Find(".op-undo").Click();

        // Assert
        Eventually.Assert(() => SentUndos().ShouldBe([7]));
    }

    [Fact]
    public async Task SendsTheShownActionsId_ForTheUndoKey()
    {
        // Arrange
        IRenderedComponent<PlatformOperatorPage> cut = RenderWithUndo(Undoable(7));

        // Act
        await cut.InvokeAsync(() => cut.Instance.PressAsync("undo"));

        // Assert
        SentUndos().ShouldBe([7]);
    }

    [Fact]
    public async Task SendsNoSecondUndo_UntilAStateWithAnotherActionArrives()
    {
        // Arrange
        IRenderedComponent<PlatformOperatorPage> cut = RenderWithUndo(Undoable(7));
        await cut.InvokeAsync(() => cut.Instance.PressAsync("undo"));

        // Act
        await cut.InvokeAsync(() => cut.Instance.PressAsync("undo"));
        List<int> beforeTheState = SentUndos();
        bool disabledBeforeTheState = cut.Find(".op-undo").HasAttribute("disabled");
        _api.Push(_api.Current! with { Undo = Undoable(6) });
        await cut.WaitForAssertionAsync(() => cut.Find(".op-undo").HasAttribute("disabled").ShouldBeFalse(), Patience);
        await cut.InvokeAsync(() => cut.Instance.PressAsync("undo"));

        // Assert
        beforeTheState.ShouldBe([7]);
        disabledBeforeTheState.ShouldBeTrue();
        SentUndos().ShouldBe([7, 6]);
    }

    [Fact]
    public async Task EnablesTheUndoButton_WhenTheNewStateArrivedBeforeTheAnswer()
    {
        // Arrange
        TaskCompletionSource answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _api.PostAnswer = async () =>
        {
            await answer.Task;
            return new HttpResponseMessage(HttpStatusCode.NoContent);
        };
        IRenderedComponent<PlatformOperatorPage> cut = RenderWithUndo(Undoable(7));
        Task press = cut.InvokeAsync(() => cut.Instance.PressAsync("undo"));
        _api.Push(_api.Current! with { Undo = Undoable(6) with { Name = "Páll" } });
        await cut.WaitForAssertionAsync(() => cut.Find(".op-undo-name").TextContent.ShouldBe("Páll"), Patience);
        bool disabledWhileSent = cut.Find(".op-undo").HasAttribute("disabled");

        // Act
        answer.SetResult();
        await press;

        // Assert
        disabledWhileSent.ShouldBeTrue();
        cut.Find(".op-undo").HasAttribute("disabled").ShouldBeFalse();
    }

    [Fact]
    public async Task SaysNothingWasUndone_AndKeepsTheButtonOn_WhenTheActionIsNoLongerTheNewest()
    {
        // Arrange
        _api.PostAnswer = () => Task.FromResult(Conflict(ErrorCodes.PlatformsUndoNotNewest));
        IRenderedComponent<PlatformOperatorPage> cut = RenderWithUndo(Undoable(7));

        // Act
        await cut.InvokeAsync(() => cut.Instance.PressAsync("undo"));

        // Assert
        cut.Find(".op-error").TextContent.ShouldBe("Staðan hefur breyst. Ekkert var afturkallað.");
        cut.Find(".op-undo").HasAttribute("disabled").ShouldBeFalse();
    }

    [Fact]
    public async Task Removal_Succeeds_WhenTheCallToDetachIsLost()
    {
        // Arrange
        BunitJSModuleInterop keys = SetupKeys();
        keys.SetupVoid("detach").SetCanceled();
        _api.Current = State(new PlatformPosition(1, 1, Discipline.Squat, 1));
        IRenderedComponent<PlatformOperatorPage> cut = Render();
        await cut.WaitForAssertionAsync(() => keys.VerifyInvoke("attach"), Patience);

        // Act
        Exception? thrown = await Record.ExceptionAsync(async () => await cut.Instance.DisposeAsync());

        // Assert
        thrown.ShouldBeNull();
    }

    private static PlatformUndoAction Undoable(int id) => new(id, PlatformActionKind.BarReady, "Jón", 1, null, null);

    private static PlatformWait Wait(PlatformWaitKind kind, int? session)
    {
        DateTime now = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        return kind == PlatformWaitKind.Break
            ? new PlatformWait(kind, Discipline.Bench, session, now.AddSeconds(582), now.AddSeconds(402), null, false)
            : new PlatformWait(kind, Discipline.Squat, session, now.AddHours(16), now.AddHours(16).AddMinutes(-3), null, false);
    }

    private static PlatformOtherGroup WaitingGroup(decimal? opener) =>
        new(
            2,
            1,
            Discipline.Squat,
            [
                new PlatformTableRow(31, 9, "Hekla", [new PlatformAttemptCell(1, opener, null), new PlatformAttemptCell(2, null, null), new PlatformAttemptCell(3, null, null)], RackSettings.None, Withdrawn: false, [], [new PlatformOpener(Discipline.Squat, opener), new PlatformOpener(Discipline.Bench, 55m)]),
                new PlatformTableRow(32, 10, "Logi", [new PlatformAttemptCell(1, 90m, null), new PlatformAttemptCell(2, null, null), new PlatformAttemptCell(3, null, null)], RackSettings.None, Withdrawn: true, [], []),
            ]);

    private static PlatformTableRow LiftingRow(int id, string name, List<PlatformAttemptCell> attempts, bool withdrawn = false) =>
        new(id, id, name, attempts, RackSettings.None, withdrawn, [], []);

    private static HttpResponseMessage Conflict(string code) =>
        new(HttpStatusCode.Conflict) { Content = new StringContent(JsonSerializer.Serialize(new ErrorResponse(code, code), JsonSerializerOptions.Web), System.Text.Encoding.UTF8, "application/json") };

    private static PlatformState SecondPlatformState()
    {
        PlatformTableRow lifting = new(22, 3, "Dagný", [new PlatformAttemptCell(1, 60m, null), new PlatformAttemptCell(2, null, null), new PlatformAttemptCell(3, null, null)], RackSettings.None, Withdrawn: false, [], []);
        return new PlatformState(
            Slug,
            "Running Meet",
            2,
            new PlatformPosition(3, 1, Discipline.Bench, 1),
            new PlatformLifter(22, "Dagný", 3, 60m, IsWeightGiven: false, RackSettings.None),
            null,
            [],
            [],
            [],
            [],
            [lifting],
            [],
            [Discipline.Squat, Discipline.Bench, Discipline.Deadlift],
            new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            Wait: null,
            Undo: null,
            []);
    }

    private static PlatformState Attempt(int lifter, Discipline lift, short round) =>
        State(new PlatformPosition(1, 1, lift, round)) with
        {
            Current = new PlatformLifter(lifter, "Bergdís", 7, 80m, IsWeightGiven: false, RackSettings.None),
        };

    private static List<(string Text, string? Class, bool Disabled)> MarkButtons(IRenderedComponent<PlatformOperatorPage> cut) =>
        [.. cut.FindAll(".op-good, .op-bad").Select(b => (b.TextContent, b.GetAttribute("class"), b.HasAttribute("disabled")))];

    private static AttemptClock Clock(bool stopped)
    {
        DateTime started = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        return new AttemptClock(started, stopped ? started.AddSeconds(20) : null);
    }

    private static void SaveRack(IRenderedComponent<PlatformOperatorPage> cut) =>
        cut.FindAll(".op-dialog-rack button").Single(b => b.TextContent == "Vista statíf").Click();

    private static PlatformState State(PlatformPosition? position, RackSettings? lifterSettings = null, PlatformTableRow[]? table = null, PlatformOtherGroup? waiting = null)
    {
        RackSettings settings = lifterSettings ?? RackSettings.None;
        PlatformTableRow finished = new(
            11,
            4,
            "Alda Sif",
            [new PlatformAttemptCell(1, 100m, true), new PlatformAttemptCell(2, 105m, true), new PlatformAttemptCell(3, 107.5m, false)],
            RackSettings.None,
            Withdrawn: false,
            [new PlatformMarkedAttempt(Discipline.Squat, 1, 100m, true), new PlatformMarkedAttempt(Discipline.Squat, 2, 105m, true), new PlatformMarkedAttempt(Discipline.Squat, 3, 107.5m, false)],
            []);
        PlatformTableRow lifting = new(12, 7, "Bergdís", [new PlatformAttemptCell(1, 80m, null), new PlatformAttemptCell(2, null, null), new PlatformAttemptCell(3, null, null)], settings, Withdrawn: false, [], []);

        return new PlatformState(
            Slug,
            "Running Meet",
            1,
            position,
            position is null ? null : new PlatformLifter(12, "Bergdís", 7, 80m, IsWeightGiven: false, settings),
            null,
            [],
            [],
            [],
            [],
            position is null ? [] : table ?? [lifting],
            waiting is null ? [new PlatformOtherGroup(1, 1, Discipline.Squat, [finished])] : [new PlatformOtherGroup(1, 1, Discipline.Squat, [finished]), waiting],
            [Discipline.Squat, Discipline.Bench, Discipline.Deadlift],
            new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            Wait: null,
            Undo: null,
            position is null ? [] : [new PlatformSessionGroup(position.GroupNumber, [SessionLifter(12, 7, "Bergdís", settings, squat: 80m)])]);
    }

    private static PlatformSessionLifter SessionLifter(int id, int? lot, string name, RackSettings? settings = null, decimal? squat = null, bool withdrawn = false, params PlatformAttemptCell[] squatCells)
    {
        static IReadOnlyList<PlatformAttemptCell> Rounds(decimal? opener) => [new(1, opener, null), new(2, null, null), new(3, null, null)];

        return new(
            id,
            lot,
            name,
            settings ?? RackSettings.None,
            withdrawn,
            [
                new PlatformSessionLift(Discipline.Squat, squatCells.Length > 0 ? squatCells : Rounds(squat)),
                new PlatformSessionLift(Discipline.Bench, Rounds(null)),
                new PlatformSessionLift(Discipline.Deadlift, Rounds(null)),
            ]);
    }

    private static PlatformState SheetState(PlatformPosition position, params PlatformSessionGroup[] groups) =>
        State(position) with { SessionGroups = groups };

    private static List<string> Headings(IRenderedComponent<PlatformOperatorPage> cut) =>
        cut.FindAll(".op-print").Select(sheet => sheet.QuerySelectorAll("p")[0].TextContent).ToList();

    private static List<string> Cells(IElement row) => row.QuerySelectorAll("td").Select(td => td.TextContent).ToList();

    private static PendingNextWeight Pending(short round, decimal? lastWeight, bool? lastGood) =>
        new(12, "Bergdís", Discipline.Squat, round, lastWeight, lastGood, lastWeight, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));

    private static PlatformState SkippedState(short round)
    {
        List<PlatformAttemptCell> cells = [new(1, 80m, null), new(2, null, null), new(3, null, null)];
        cells[round - 1] = new PlatformAttemptCell(round, null, null, Skipped: true);
        return State(new PlatformPosition(1, 1, Discipline.Squat, round), table: [LiftingRow(12, "Bergdís", cells)]);
    }

    private static List<string?> FocusedFields(BunitJSModuleInterop keys) =>
        [.. keys.Invocations.Where(i => i.Identifier == "focusWeight").Select(i => i.Arguments[0] as string)];

    private static void ClickSkip(IRenderedComponent<PlatformOperatorPage> cut) =>
        cut.FindAll(".op-dialog-actions button").Single(b => b.TextContent == "Sleppa tilraun").Click();

    private BunitJSModuleInterop SetupKeys()
    {
        BunitJSModuleInterop keys = _context.JSInterop.SetupModule("./Features/Platforms/PlatformOperatorPage.razor.js");
        keys.Mode = JSRuntimeMode.Loose;
        return keys;
    }

    private IRenderedComponent<PlatformOperatorPage> RenderWithTheSkipDialogOpen(short round, params PendingNextWeight[] pending)
    {
        _api.Current = State(new PlatformPosition(1, 1, Discipline.Squat, round)) with { PendingWeights = pending };
        IRenderedComponent<PlatformOperatorPage> cut = Render();
        cut.WaitForAssertion(() => cut.Find("tr.op-row--current .op-link").HasAttribute("disabled").ShouldBeFalse(), Patience);
        cut.Find("tr.op-row--current .op-link").Click();
        return cut;
    }

    private IRenderedComponent<PlatformOperatorPage> Render() =>
        _context.Render<PlatformOperatorPage>(parameters => parameters
            .Add(p => p.Slug, Slug)
            .Add(p => p.Number, 1));

    private IRenderedComponent<PlatformOperatorPage> RenderReadyToMark(AttemptClock? clock)
    {
        _api.Current = State(new PlatformPosition(1, 1, Discipline.Squat, 1)) with { Clock = clock };
        IRenderedComponent<PlatformOperatorPage> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".op-good").HasAttribute("disabled").ShouldBeFalse(), Patience);
        return cut;
    }

    private IRenderedComponent<PlatformOperatorPage> RenderWithUndo(PlatformUndoAction? undo)
    {
        _api.Current = State(new PlatformPosition(1, 1, Discipline.Squat, 1)) with { Undo = undo };
        IRenderedComponent<PlatformOperatorPage> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".op-good").HasAttribute("disabled").ShouldBeFalse(), Patience);
        return cut;
    }

    // Each state names a different action to undo, so the page shows when it has received it.
    private void Receive(IRenderedComponent<PlatformOperatorPage> cut, PlatformState state)
    {
        string lifter = $"Móttaka{++_received}";
        _api.Push(state with { Undo = new PlatformUndoAction(_received, PlatformActionKind.BarReady, lifter, 1, null, null) });
        cut.WaitForAssertion(() => cut.Find(".op-undo").TextContent.ShouldContain(lifter), Patience);
    }

    private List<int> SentUndos()
    {
        _api.Posts.ShouldAllBe(p => p.Action == $"/meets/{Slug}/platforms/1/undo");
        return [.. _api.Posts.Select(p => JsonSerializer.Deserialize<UndoCommand>(p.Body, JsonSerializerOptions.Web)!.PlatformActionId)];
    }

    private void ShouldHavePostedMark(bool good, int lifter = 12)
    {
        (string action, string body) = _api.Posts.ShouldHaveSingleItem();
        action.ShouldBe($"/meets/{Slug}/platforms/1/marks");
        JsonSerializer.Deserialize<MarkLiftCommand>(body, JsonSerializerOptions.Web).ShouldBe(new MarkLiftCommand(lifter, Discipline.Squat, 1, good));
    }

    private RackSettings SentSettings() => SentCorrections().ShouldHaveSingleItem().Settings;

    private IReadOnlyList<RackSetting> SentChanges() => SentCorrections().ShouldHaveSingleItem().Changed;

    private List<CorrectRackCommand> SentCorrections()
    {
        _api.Posts.ShouldAllBe(p => p.Action == $"/meets/{Slug}/platforms/1/corrections/rack");
        return [.. _api.Posts.Select(p => JsonSerializer.Deserialize<CorrectRackCommand>(p.Body, JsonSerializerOptions.Web)!)];
    }

    private IRenderedComponent<PlatformOperatorPage> RenderWithTheLiftingLiftersDialogOpen(Discipline lift, RackSettings settings)
    {
        _api.Current = State(new PlatformPosition(1, 1, lift, 1), settings);
        IRenderedComponent<PlatformOperatorPage> cut = Render();
        cut.WaitForAssertion(() => cut.Find("tr.op-row--current .op-link").HasAttribute("disabled").ShouldBeFalse(), Patience);
        cut.Find("tr.op-row--current .op-link").Click();
        return cut;
    }

    private IRenderedComponent<PlatformOperatorPage> RenderWithTheWaitingLiftersDialogOpen()
    {
        _api.Current = State(new PlatformPosition(1, 1, Discipline.Squat, 1), waiting: WaitingGroup(102.25m));
        IRenderedComponent<PlatformOperatorPage> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".op-others button.op-at-edit"), Patience);
        cut.FindAll(".op-others .op-link")[1].Click();
        return cut;
    }

    // Opens a platform's stream with one state and keeps it open; records every press. The meet bar's answer is a 404
    // unless a test gives one.
    private sealed class PlatformApi : HttpMessageHandler
    {
        private readonly ConcurrentQueue<PushStream> _streams = new();
        private readonly ConcurrentDictionary<int, TaskCompletionSource> _heldStreams = new();
        private int _managementReads;

        internal PlatformState? Current { get; set; }

        // The state of platform 2.
        internal PlatformState? Second { get; set; }

        internal (HttpStatusCode Status, string Code)? Refusal { get; set; }

        internal MeetManagement? Management { get; set; }

        internal Func<Task<HttpResponseMessage>>? PostAnswer { get; set; }

        // Leaves every press unanswered until the request is given up.
        internal bool NeverAnswersPosts { get; set; }

        internal int ManagementReads => _managementReads;

        internal ConcurrentQueue<(string Action, string Body)> Posts { get; } = new();

        internal ConcurrentQueue<int> StreamRequests { get; } = new();

        // Sends a state down every stream that is open.
        internal void Push(PlatformState state)
        {
            foreach (PushStream stream in _streams)
            {
                stream.Push($"event: state\ndata: {JsonSerializer.Serialize(state, JsonSerializerOptions.Web)}\n\n");
            }
        }

        internal void EndStreams()
        {
            foreach (PushStream stream in _streams)
            {
                stream.End();
            }
        }

        // Holds the stream's answer until the test releases it, also after the page has stopped waiting for it, as an
        // answer still on its way does.
        internal TaskCompletionSource HoldStream(int number) =>
            _heldStreams.GetOrAdd(number, _ => new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string path = request.RequestUri!.AbsolutePath;

            if (path == $"/meets/{Slug}/management")
            {
                Interlocked.Increment(ref _managementReads);
                return Management is null
                    ? new HttpResponseMessage(HttpStatusCode.NotFound)
                    : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(Management, JsonSerializerOptions.Web), System.Text.Encoding.UTF8, "application/json") };
            }

            if (path.StartsWith($"/meets/{Slug}/platforms/", StringComparison.Ordinal) && path.EndsWith("/stream", StringComparison.Ordinal))
            {
                int number = int.Parse(path.Split('/')[4], System.Globalization.CultureInfo.InvariantCulture);
                StreamRequests.Enqueue(number);

                if (_heldStreams.TryGetValue(number, out TaskCompletionSource? held))
                {
                    await held.Task;
                }

                if (Refusal is (HttpStatusCode status, string code))
                {
                    return status == HttpStatusCode.Conflict ? Conflict(code) : new HttpResponseMessage(status);
                }

                PushStream stream = new();
                _streams.Enqueue(stream);
                stream.Push($"event: state\ndata: {JsonSerializer.Serialize(number == 2 ? Second : Current, JsonSerializerOptions.Web)}\n\n");
                StreamContent content = new(stream);
                content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("text/event-stream");
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
            }

            if (request.Method == HttpMethod.Post)
            {
                Posts.Enqueue((path, await request.Content!.ReadAsStringAsync(cancellationToken)));
                if (NeverAnswersPosts)
                {
                    await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
                }

                if (PostAnswer is not null)
                {
                    return await PostAnswer();
                }

                return new HttpResponseMessage(HttpStatusCode.NoContent);
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }

        protected override void Dispose(bool disposing)
        {
            foreach (PushStream stream in _streams)
            {
                stream.End();
            }

            base.Dispose(disposing);
        }
    }
}
