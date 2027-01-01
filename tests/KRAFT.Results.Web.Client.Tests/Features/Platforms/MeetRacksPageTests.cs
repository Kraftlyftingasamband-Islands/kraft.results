using System.Net;
using System.Net.Http.Json;
using System.Reflection;

using AngleSharp.Dom;

using Bunit;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.Web.Client.Features.Platforms;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Platforms;

public sealed class MeetRacksPageTests : IDisposable
{
    private const string InvalidNumber = "Statíf, öryggi og blokkir eru heilar tölur frá 1 til 99.";
    private const string SaveFailed = "Ekki tókst að vista. Reyndu aftur.";

    private static readonly Discipline[] Powerlifting = [Discipline.Squat, Discipline.Bench, Discipline.Deadlift];
    private static readonly RackSettings Complete = RackSettings.None with { SquatRackHeight = 8, BenchRackHeight = 5, BenchSafetyHeight = 2 };

    private readonly BunitContext _context = new();
    private readonly RacksApi _api = new();
    private readonly HttpClient _httpClient;
    private readonly BunitJSModuleInterop _print;

    public MeetRacksPageTests()
    {
        _httpClient = new HttpClient(_api) { BaseAddress = new Uri("https://api.example.com") };
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        _print = _context.JSInterop.SetupModule("./Components/PrintSheets.razor.js").SetupModule(invocation => invocation.Identifier == "attach");
        _print.Mode = JSRuntimeMode.Loose;
        _context.AddAuthorization().SetAuthorized("operator").SetRoles("MeetOperator");
        _context.Services.AddSingleton(_httpClient);
    }

    public void Dispose()
    {
        _context.Dispose();
        _httpClient.Dispose();
        _api.Dispose();
    }

    [Fact]
    public void AdmitsAdminsAndMeetOperators()
    {
        // Act
        AuthorizeAttribute? attribute = typeof(MeetRacksPage).GetCustomAttribute<AuthorizeAttribute>();

        // Assert
        attribute.ShouldNotBeNull();
        attribute.Roles.ShouldBe("Admin,MeetOperator");
    }

    [Fact]
    public void ShowsTheMeetsTitle_UnderTheMeetBar_WithStatifAsTheCurrentPage()
    {
        // Act
        IRenderedComponent<MeetRacksPage> cut = RenderLoaded();

        // Assert
        cut.Find("h1").TextContent.ShouldBe("Íslandsmót");
        cut.WaitForAssertion(() => cut.Find("nav.meet-bar a[aria-current=page]").TextContent.ShouldBe("Statíf"));
        cut.Find("nav.meet-bar").NextElementSibling!.TagName.ShouldBe("H1");
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, "Meets.NotFound", "Mótið fannst ekki.")]
    [InlineData(HttpStatusCode.Forbidden, "Forbidden", "Þú hefur ekki aðgang að undirbúningi þessa móts.")]
    [InlineData(HttpStatusCode.Conflict, ErrorCodes.PreparationInternationalMeet, "Alþjóðleg mót eru ekki undirbúin hér.")]
    [InlineData(HttpStatusCode.InternalServerError, "Unexpected", "Ekki tókst að sækja statífstillingarnar.")]
    public void ExplainsWhyTheRacksCannotBeShown(HttpStatusCode status, string code, string message)
    {
        // Arrange
        _api.LoadError = (status, code);

        // Act
        IRenderedComponent<MeetRacksPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find("[role=alert]").TextContent.ShouldBe(message));
        cut.FindAll("h1").ShouldBeEmpty();
    }

    [Fact]
    public void OpensOnTheFirstGroupByNumber_WithAButtonPerGroupAndOneForThoseWithoutAGroup()
    {
        // Arrange
        _api.Groups = [new RackGroup(12, 2, 1, [Lifter("kjartan", "Kjartan", 5)]), new RackGroup(11, 1, 1, [Lifter("edda", "Edda", 3)])];
        _api.Unplaced = [Lifter("seinn", "Seinn", null)];

        // Act
        IRenderedComponent<MeetRacksPage> cut = RenderLoaded();

        // Assert
        cut.Find("h2").TextContent.ShouldBe("Statíf, holl 1");
        cut.FindAll(".rk-groups button").Select(b => b.TextContent).ShouldBe(["Holl 2", "Holl 1", "Án holls"], ignoreOrder: true);
        cut.Find(".rk-groups button[aria-pressed=true]").TextContent.ShouldBe("Holl 1");
        cut.Find(".rk-name").TextContent.ShouldBe("Edda");
    }

    [Fact]
    public void ShowsLiftersWithoutAGroup_UnderAnHolls()
    {
        // Arrange
        _api.Unplaced = [Lifter("seinn", "Seinn", null)];
        IRenderedComponent<MeetRacksPage> cut = RenderLoaded();

        // Act
        cut.FindAll(".rk-groups button").Single(b => b.TextContent == "Án holls").Click();

        // Assert
        cut.Find("h2").TextContent.ShouldBe("Statíf, án holls");
        cut.Find(".rk-lot").TextContent.ShouldBe("–");
        cut.Find(".rk-name").TextContent.ShouldBe("Seinn");
        cut.Find(".rk-class").TextContent.ShouldBe("Konur 63 kg");
    }

    [Fact]
    public void MarksOnlyLiftersWithoutAWeighInAsWaiting()
    {
        // Arrange
        _api.Groups = [new RackGroup(11, 1, 1, [Lifter("edda", "Edda", 3, weighedIn: true), Lifter("gerdur", "Gerður", 4)])];

        // Act
        IRenderedComponent<MeetRacksPage> cut = RenderLoaded();

        // Assert
        Row(cut, "edda").TextContent.ShouldNotContain("Bíður vigtunar");
        Row(cut, "gerdur").TextContent.ShouldContain("Bíður vigtunar");
    }

    [Fact]
    public void OpensEveryFieldOfBothRacks_NamedByRackSettingAndLifter()
    {
        // Act
        IRenderedComponent<MeetRacksPage> cut = RenderLoaded();

        // Assert
        FieldNames(cut).ShouldBe(
        [
            "Hnébeygjustatíf, hæð, Edda",
            "Hnébeygjustatíf, staða, Edda",
            "Hnébeygjustatíf, athugasemd, Edda",
            "Bekkpressustatíf, hæð, Edda",
            "Bekkpressustatíf, öryggi, Edda",
            "Bekkpressustatíf, ályfting, Edda",
            "Bekkpressustatíf, blokkir, Edda",
            "Bekkpressustatíf, athugasemd, Edda",
        ]);
        cut.FindAll("[role=radiogroup][aria-label^=Bekkpressustatíf] label").Select(l => l.TextContent.Trim()).ShouldBe(["Já", "Nei"]);
    }

    [Theory]
    [InlineData(Discipline.Bench)]
    [InlineData(Discipline.Bench, Discipline.Deadlift)]
    public void HasNoSquatFieldsOrPositionHint_InAMeetWithoutTheSquat(params Discipline[] disciplines)
    {
        // Arrange
        _api.Disciplines = disciplines;

        // Act
        IRenderedComponent<MeetRacksPage> cut = RenderLoaded();

        // Assert
        FieldNames(cut).Count.ShouldBe(5);
        FieldNames(cut).ShouldAllBe(n => n!.StartsWith("Bekkpressustatíf", StringComparison.Ordinal));
        cut.FindAll(".rk-hints > span").Select(s => s.TextContent).ShouldBe(["Enter næsti reitur", "↑ ↓ sami reitur, annar keppandi"]);
    }

    [Fact]
    public void HintsAtThePositionKeys_WhenTheSquatIsContested()
    {
        // Act
        IRenderedComponent<MeetRacksPage> cut = RenderLoaded();

        // Assert
        cut.FindAll(".rk-hints > span").Select(s => s.TextContent).ShouldBe(["Enter næsti reitur", "↑ ↓ sami reitur, annar keppandi", "1–4 staða"]);
        cut.FindAll(".rk-hints kbd").Select(k => k.TextContent).ShouldBe(["Enter", "↑", "↓", "1", "4"]);
    }

    [Fact]
    public void ShowsNoRows_InADeadliftOnlyMeet()
    {
        // Arrange
        _api.Disciplines = [Discipline.Deadlift];

        // Act
        IRenderedComponent<MeetRacksPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".rk-root").TextContent.Trim().ShouldBe("Engar statífstillingar eru í réttstöðulyftu."));
        cut.FindAll("nav.meet-bar").ShouldHaveSingleItem();
        cut.FindAll("[data-rack-lifter]").ShouldBeEmpty();
    }

    [Theory]
    [InlineData(null, "Bein")]
    [InlineData(SquatRackPosition.LeftIn, "Vinstri inn")]
    public void ShowsTheStoredPosition_OrBeinWithoutOne(SquatRackPosition? stored, string chosen)
    {
        // Arrange
        _api.Groups = [new RackGroup(11, 1, 1, [Lifter("edda", "Edda", 3, RackSettings.None with { SquatRackPosition = stored })])];

        // Act
        IRenderedComponent<MeetRacksPage> cut = RenderLoaded();

        // Assert
        cut.Find("button[role=radio][aria-checked=true]").TextContent.ShouldContain(chosen);
    }

    [Theory]
    [InlineData(new[] { Discipline.Squat, Discipline.Bench, Discipline.Deadlift }, null, 5, 2, true)]
    [InlineData(new[] { Discipline.Squat, Discipline.Bench, Discipline.Deadlift }, 8, null, 2, true)]
    [InlineData(new[] { Discipline.Squat, Discipline.Bench, Discipline.Deadlift }, 8, 5, null, true)]
    [InlineData(new[] { Discipline.Squat, Discipline.Bench, Discipline.Deadlift }, 8, 5, 2, false)]
    [InlineData(new[] { Discipline.Bench }, null, 5, 2, false)]
    public void CountsALifterWithoutAContestedLiftsHeights(Discipline[] disciplines, int? squat, int? bench, int? safety, bool lacks)
    {
        // Arrange
        _api.Disciplines = disciplines;
        RackSettings settings = RackSettings.None with { SquatRackHeight = squat, BenchRackHeight = bench, BenchSafetyHeight = safety };
        _api.Groups = [new RackGroup(11, 1, 1, [Lifter("edda", "Edda", 3, settings), Lifter("gerdur", "Gerður", 4, Complete)])];

        // Act
        IRenderedComponent<MeetRacksPage> cut = RenderLoaded();

        // Assert
        cut.Find(".rk-counter").TextContent.ShouldBe($"Vantar stillingar hjá {(lacks ? 1 : 0)} af 2");
        Row(cut, "edda").TextContent.Contains("Vantar stillingar", StringComparison.Ordinal).ShouldBe(lacks);
    }

    [Fact]
    public void CountsTheLifterNoMore_OnceTheMissingHeightIsSaved()
    {
        // Arrange
        _api.Groups = [new RackGroup(11, 1, 1, [Lifter("edda", "Edda", 3, Complete with { SquatRackHeight = null })])];
        IRenderedComponent<MeetRacksPage> cut = RenderLoaded();
        cut.Find(".rk-counter").TextContent.ShouldBe("Vantar stillingar hjá 1 af 1");

        // Act
        Field(cut, "Hnébeygjustatíf, hæð, Edda").Change("9");

        // Assert
        cut.WaitForAssertion(() => cut.Find(".rk-counter").TextContent.ShouldBe("Vantar stillingar hjá 0 af 1"));
        cut.FindAll(".rk-lacking").ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Hnébeygjustatíf, hæð, Edda", "12", RackSetting.SquatRackHeight)]
    [InlineData("Hnébeygjustatíf, athugasemd, Edda", "Kalla", RackSetting.SquatNote)]
    [InlineData("Bekkpressustatíf, hæð, Edda", "12", RackSetting.BenchRackHeight)]
    [InlineData("Bekkpressustatíf, öryggi, Edda", "12", RackSetting.BenchSafetyHeight)]
    [InlineData("Bekkpressustatíf, blokkir, Edda", "12", RackSetting.BenchBlocksCm)]
    [InlineData("Bekkpressustatíf, athugasemd, Edda", "Kalla", RackSetting.BenchNote)]
    public void SendsOneSetting_WhenAFieldIsLeftChanged(string label, string typed, RackSetting setting)
    {
        // Arrange
        IRenderedComponent<MeetRacksPage> cut = RenderLoaded();

        // Act
        Field(cut, label).Change(typed);
        Leave(cut, label);

        // Assert
        cut.WaitForAssertion(() => Row(cut, "edda").TextContent.ShouldContain("Vistað"));
        (string slug, ChangeRackSettingCommand command) = _api.Saves.ShouldHaveSingleItem();
        slug.ShouldBe("edda");
        command.Setting.ShouldBe(setting);
        ValueOf(command).ShouldBe(typed);
    }

    [Fact]
    public void SendsThePosition_WhenItIsChosen()
    {
        // Arrange
        IRenderedComponent<MeetRacksPage> cut = RenderLoaded();

        // Act
        cut.FindAll("button[role=radio]")[2].Click();

        // Assert
        Eventually.Assert(() => _api.Saves.ShouldHaveSingleItem().Command.ShouldBe(
            new ChangeRackSettingCommand(RackSetting.SquatRackPosition, RackSettings.None with { SquatRackPosition = SquatRackPosition.LeftIn })));
    }

    [Fact]
    public void SendsTheLiftOff_WhenItIsChosen()
    {
        // Arrange
        IRenderedComponent<MeetRacksPage> cut = RenderLoaded();

        // Act
        cut.FindAll("[role=radiogroup] input[type=radio]")[1].Change("on");

        // Assert
        Eventually.Assert(() => _api.Saves.ShouldHaveSingleItem().Command.ShouldBe(
            new ChangeRackSettingCommand(RackSetting.BenchLiftOff, RackSettings.None with { BenchLiftOff = false })));
    }

    [Fact]
    public void ClearsTheSetting_WhenItsFieldIsEmptied()
    {
        // Arrange
        _api.Groups = [new RackGroup(11, 1, 1, [Lifter("edda", "Edda", 3, Complete)])];
        IRenderedComponent<MeetRacksPage> cut = RenderLoaded();

        // Act
        Field(cut, "Bekkpressustatíf, öryggi, Edda").Change(string.Empty);

        // Assert
        Eventually.Assert(() => _api.Saves.ShouldHaveSingleItem().Command.ShouldBe(new ChangeRackSettingCommand(RackSetting.BenchSafetyHeight, RackSettings.None)));
        cut.WaitForAssertion(() => cut.Find(".rk-counter").TextContent.ShouldBe("Vantar stillingar hjá 1 af 1"));
    }

    [Fact]
    public void SendsNothing_WhenAFieldIsLeftAsItWas()
    {
        // Arrange
        IRenderedComponent<MeetRacksPage> cut = RenderLoaded();

        // Act
        Leave(cut, "Bekkpressustatíf, hæð, Edda");

        // Assert
        _api.Saves.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("0")]
    [InlineData("100")]
    [InlineData("8,5")]
    [InlineData("-3")]
    [InlineData("átta")]
    public void KeepsANumberOutsideTheRange_WithoutSendingIt(string typed)
    {
        // Arrange
        IRenderedComponent<MeetRacksPage> cut = RenderLoaded();

        // Act
        Field(cut, "Bekkpressustatíf, hæð, Edda").Change(typed);

        // Assert
        cut.Find("[data-rack-lifter=edda] [role=alert]").TextContent.ShouldBe(InvalidNumber);
        Field(cut, "Bekkpressustatíf, hæð, Edda").GetAttribute("value").ShouldBe(typed);
        Field(cut, "Bekkpressustatíf, hæð, Edda").GetAttribute("aria-invalid").ShouldBe("true");
        _api.Saves.ShouldBeEmpty();
    }

    [Fact]
    public void KeepsARefusedValue_AndSendsItAgain_WhenTheFieldIsLeftAgain()
    {
        // Arrange
        _api.RefusesSaves = true;
        IRenderedComponent<MeetRacksPage> cut = RenderLoaded();
        Field(cut, "Bekkpressustatíf, hæð, Edda").Change("7");
        cut.WaitForAssertion(() => cut.Find("[data-rack-lifter=edda] [role=alert]").TextContent.ShouldBe(SaveFailed));
        Field(cut, "Bekkpressustatíf, hæð, Edda").GetAttribute("value").ShouldBe("7");
        _api.RefusesSaves = false;

        // Act
        Leave(cut, "Bekkpressustatíf, hæð, Edda");

        // Assert
        cut.WaitForAssertion(() => Row(cut, "edda").TextContent.ShouldContain("Vistað"));
        _api.Saves.Select(s => s.Command.Settings.BenchRackHeight).ShouldBe([7, 7]);
        cut.FindAll("[role=alert]").ShouldBeEmpty();
    }

    [Fact]
    public void SaysVistadOnTheRowSavedLast()
    {
        // Arrange
        _api.Groups = [new RackGroup(11, 1, 1, [Lifter("edda", "Edda", 3), Lifter("gerdur", "Gerður", 4)])];
        IRenderedComponent<MeetRacksPage> cut = RenderLoaded();
        Field(cut, "Bekkpressustatíf, hæð, Edda").Change("7");
        cut.WaitForAssertion(() => Row(cut, "edda").TextContent.ShouldContain("Vistað"));

        // Act
        Field(cut, "Bekkpressustatíf, hæð, Gerður").Change("6");

        // Assert
        cut.WaitForAssertion(() => Row(cut, "gerdur").TextContent.ShouldContain("Vistað"));
        Row(cut, "edda").TextContent.ShouldNotContain("Vistað");
    }

    [Fact]
    public void KeepsOneLiftersSavesInOrder_WithoutHoldingUpAnotherLifter()
    {
        // Arrange
        _api.Groups = [new RackGroup(11, 1, 1, [Lifter("edda", "Edda", 3), Lifter("gerdur", "Gerður", 4)])];
        IRenderedComponent<MeetRacksPage> cut = RenderLoaded();
        TaskCompletionSource answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _api.HoldFirstSave = answer.Task;

        // Act
        Field(cut, "Bekkpressustatíf, hæð, Edda").Change("7");
        Field(cut, "Bekkpressustatíf, öryggi, Edda").Change("3");
        Field(cut, "Bekkpressustatíf, hæð, Gerður").Change("6");

        // Assert
        Eventually.Assert(() => _api.Saves.Select(s => (s.Slug, s.Command.Setting)).ShouldBe([("edda", RackSetting.BenchRackHeight), ("gerdur", RackSetting.BenchRackHeight)]));
        answer.SetResult();
        Eventually.Assert(() => _api.Saves.Select(s => (s.Slug, s.Command.Setting)).ShouldBe(
            [("edda", RackSetting.BenchRackHeight), ("gerdur", RackSetting.BenchRackHeight), ("edda", RackSetting.BenchSafetyHeight)]));
    }

    [Fact]
    public void KeepsWhatWasTypedInOtherFields_AndShowsWhatOthersSaved_AfterASave()
    {
        // Arrange
        IRenderedComponent<MeetRacksPage> cut = RenderLoaded();
        Field(cut, "Bekkpressustatíf, blokkir, Edda").Change("500");
        _api.Apply("edda", new ChangeRackSettingCommand(RackSetting.SquatRackHeight, RackSettings.None with { SquatRackHeight = 11 }));

        // Act
        Field(cut, "Bekkpressustatíf, hæð, Edda").Change("7");

        // Assert
        cut.WaitForAssertion(() => Field(cut, "Hnébeygjustatíf, hæð, Edda").GetAttribute("value").ShouldBe("11"));
        Field(cut, "Bekkpressustatíf, hæð, Edda").GetAttribute("value").ShouldBe("7");
        Field(cut, "Bekkpressustatíf, blokkir, Edda").GetAttribute("value").ShouldBe("500");
        cut.Find("[data-rack-lifter=edda] [role=alert]").TextContent.ShouldBe(InvalidNumber);
    }

    [Fact]
    public void ListsExactLotsFirst_ThenLotsThatBeginWithTheText_ThenNamesThatContainIt()
    {
        // Arrange
        _api.Groups =
        [
            new RackGroup(11, 1, 1, [Lifter("tolf", "Tólf", 12), Lifter("lid", "Lið 1", 40)]),
            new RackGroup(12, 2, 1, [Lifter("eitt", "Eitt", 1)]),
        ];
        IRenderedComponent<MeetRacksPage> cut = RenderLoaded();

        // Act
        cut.Find(".rk-search-input").Input("1");

        // Assert
        cut.FindAll("[role=option]").Select(o => (o.QuerySelector(".rk-search-name")!.TextContent, o.QuerySelector(".rk-muted")!.TextContent)).ShouldBe(
            [("Eitt", "Holl 2"), ("Tólf", "Holl 1"), ("Lið 1", "Holl 1")]);
        cut.Find("[role=option][aria-selected=true] .rk-search-name").TextContent.ShouldBe("Eitt");
    }

    [Fact]
    public void SaysThatNoLifterWasFound()
    {
        // Arrange
        IRenderedComponent<MeetRacksPage> cut = RenderLoaded();

        // Act
        cut.Find(".rk-search-input").Input("xyz");

        // Assert
        cut.Find(".rk-search-list").HasAttribute("hidden").ShouldBeFalse();
        cut.Find(".rk-search-list").TextContent.Trim().ShouldBe("Enginn keppandi fannst");
    }

    [Fact]
    public async Task PicksFromTheTextInTheBox_WhenTheListIsOfAnOlderText()
    {
        // Arrange
        _api.Groups = [new RackGroup(11, 1, 1, [Lifter("tolf", "Tólf", 12)]), new RackGroup(12, 2, 1, [Lifter("eitt", "Eitt", 25)])];
        IRenderedComponent<MeetRacksPage> cut = RenderLoaded();
        await cut.Find(".rk-search-input").InputAsync(new ChangeEventArgs { Value = "1" });

        // Act
        await cut.InvokeAsync(() => cut.Instance.SearchKey("Enter", "25"));

        // Assert
        cut.Find("h2").TextContent.ShouldBe("Statíf, holl 2");
        cut.Find(".rk-search-list").HasAttribute("hidden").ShouldBeTrue();
        cut.Find(".rk-search-input").GetAttribute("value").ShouldBeNullOrEmpty();
    }

    [Fact]
    public async Task ArrowsMoveInTheList_AndEscapeClosesIt()
    {
        // Arrange
        _api.Groups = [new RackGroup(11, 1, 1, [Lifter("eitt", "Eitt", 1), Lifter("tolf", "Tólf", 12)])];
        IRenderedComponent<MeetRacksPage> cut = RenderLoaded();
        await cut.Find(".rk-search-input").InputAsync(new ChangeEventArgs { Value = "1" });

        // Act
        await cut.InvokeAsync(() => cut.Instance.SearchKey("ArrowDown", "1"));

        // Assert
        cut.Find("[role=option][aria-selected=true] .rk-search-name").TextContent.ShouldBe("Tólf");
        await cut.InvokeAsync(() => cut.Instance.SearchKey("ArrowUp", "1"));
        cut.Find("[role=option][aria-selected=true] .rk-search-name").TextContent.ShouldBe("Eitt");
        await cut.InvokeAsync(() => cut.Instance.SearchKey("Escape", "1"));
        cut.Find(".rk-search-list").HasAttribute("hidden").ShouldBeTrue();
    }

    [Theory]
    [InlineData(Discipline.Squat, Discipline.Bench, Discipline.Deadlift)]
    [InlineData(Discipline.Bench)]
    public void PutsThePrintButtonAfterTheCounter(params Discipline[] disciplines)
    {
        // Arrange
        _api.Disciplines = disciplines;

        // Act
        IRenderedComponent<MeetRacksPage> cut = RenderLoaded();

        // Assert
        IElement button = cut.Find(".rk-counter").NextElementSibling!;
        button.TextContent.ShouldBe("Prenta eyðublað");
        button.ClassList.ShouldContain("rk-link");
        button.HasAttribute("disabled").ShouldBeFalse();
    }

    [Fact]
    public void PrintsOneSheetForEachGroupWithLifters_OnA4LandscapeWithA10MmMargin_WhicheverGroupIsChosen()
    {
        // Arrange
        _api.Groups =
        [
            new RackGroup(12, 2, 1, [Lifter("kjartan", "Kjartan", 5)]),
            new RackGroup(11, 1, 1, [Lifter("edda", "Edda", 3)]),
            new RackGroup(13, 3, 1, []),
        ];
        IRenderedComponent<MeetRacksPage> cut = RenderLoaded();
        cut.FindAll(".rk-groups button").Single(b => b.TextContent == "Holl 2").Click();

        // Act
        PressPrint(cut);

        // Assert
        Eventually.Assert(() => _print.VerifyInvoke("print").Arguments.ShouldBe(["landscape", 10]));
        cut.FindAll(".print-sheets > .rs-sheet").Select(s => (s.QuerySelector(".rs-title")!.TextContent, s.QuerySelector(".rs-group")!.TextContent))
            .ShouldBe([("Íslandsmót", "Statíf, holl 1"), ("Íslandsmót", "Statíf, holl 2")]);
    }

    [Theory]
    [InlineData(2, "Statíf, holl 1, pallur 1|Statíf, holl 2, pallur 2")]
    [InlineData(1, "Statíf, holl 1|Statíf, holl 2")]
    public void NamesThePlatform_OnlyWhenGroupsWithLiftersAreOnMoreThanOne(int secondPlatform, string headings)
    {
        // Arrange
        _api.Groups =
        [
            new RackGroup(11, 1, 1, [Lifter("edda", "Edda", 3)]),
            new RackGroup(12, 2, secondPlatform, [Lifter("kjartan", "Kjartan", 5)]),
            new RackGroup(13, 3, 3, []),
        ];
        IRenderedComponent<MeetRacksPage> cut = RenderLoaded();

        // Act
        PressPrint(cut);

        // Assert
        cut.WaitForAssertion(() => SheetHeadings(cut).ShouldBe(headings.Split('|')));
    }

    [Fact]
    public void PrintsLiftersWithoutAGroup_OnALastSheet()
    {
        // Arrange
        _api.Unplaced = [Lifter("seinn", "Seinn", null)];
        IRenderedComponent<MeetRacksPage> cut = RenderLoaded();

        // Act
        PressPrint(cut);

        // Assert
        cut.WaitForAssertion(() => SheetHeadings(cut).ShouldBe(["Statíf, holl 1", "Statíf, án holls"]));
    }

    [Fact]
    public void PrintsAMeetWithoutGroups_AsTheSheetWithoutAGroup()
    {
        // Arrange
        _api.Groups = [];
        _api.Unplaced = [Lifter("seinn", "Seinn", null)];
        IRenderedComponent<MeetRacksPage> cut = RenderLoaded();

        // Act
        PressPrint(cut);

        // Assert
        cut.WaitForAssertion(() => SheetHeadings(cut).ShouldBe(["Statíf, án holls"]));
    }

    [Fact]
    public void ListsARowPerLifterInTheOrderRead_WithADashForALifterWithoutALot()
    {
        // Arrange
        _api.Groups = [new RackGroup(11, 1, 1, [Lifter("tolf", "Tólf", 12), Lifter("eitt", "Eitt", 40), Lifter("ari", "Ari", null)])];
        IRenderedComponent<MeetRacksPage> cut = RenderLoaded();

        // Act
        PressPrint(cut);

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".rs-lifters tbody tr")
            .Select(r => (r.Children[0].TextContent, r.Children[1].TextContent))
            .ShouldBe([("12", "Tólf"), ("40", "Eitt"), ("–", "Ari")]));
    }

    [Theory]
    [InlineData(
        new[] { Discipline.Squat, Discipline.Bench, Discipline.Deadlift },
        "Nr.|Nafn|Hnébeygja:3|Bekkpressa:5|Undirskrift",
        "Hæð|Staða|Athugas.|Hæð|Öryggi|Blokkir|Ályfting|Athugas.")]
    [InlineData(new[] { Discipline.Bench }, "Nr.|Nafn|Bekkpressa:5|Undirskrift", "Hæð|Öryggi|Blokkir|Ályfting|Athugas.")]
    public void HasAColumnPerSettingOfTheContestedLifts_InThePagesOrder(Discipline[] disciplines, string top, string below)
    {
        // Arrange
        _api.Disciplines = disciplines;
        IRenderedComponent<MeetRacksPage> cut = RenderLoaded();

        // Act
        PressPrint(cut);

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".rs-lifters thead tr").Count.ShouldBe(2));
        IReadOnlyList<IElement> rows = cut.FindAll(".rs-lifters thead tr");
        string.Join('|', rows[0].Children.Select(c => c.GetAttribute("colspan") is string span ? $"{c.TextContent}:{span}" : c.TextContent)).ShouldBe(top);
        string.Join('|', rows[1].Children.Select(c => c.TextContent)).ShouldBe(below);
    }

    [Theory]
    [InlineData(new[] { Discipline.Squat, Discipline.Bench }, "|Bein · Inn · V. inn · H. inn|||||Já · Nei||")]
    [InlineData(new[] { Discipline.Bench }, "|||Já · Nei||")]
    public void LeavesEveryBoxBlank_AlsoWithSavedSettings(Discipline[] disciplines, string boxes)
    {
        // Arrange
        _api.Disciplines = disciplines;
        _api.Groups = [new RackGroup(11, 1, 1, [Lifter("edda", "Edda", 3, new RackSettings(8, SquatRackPosition.LeftIn, "Belti", 5, 2, 10, "Kubbar", BenchLiftOff: false))])];
        IRenderedComponent<MeetRacksPage> cut = RenderLoaded();

        // Act
        PressPrint(cut);

        // Assert
        cut.WaitForAssertion(() => string.Join('|', cut.Find(".rs-lifters tbody tr").Children.Skip(2).Select(c => c.TextContent.Trim())).ShouldBe(boxes));
    }

    [Theory]
    [InlineData(
        new[] { Discipline.Squat, Discipline.Bench, Discipline.Deadlift },
        "Dragið hring um stöðu og ályftingu. Ef ekkert er merkt gildir Bein og Já. Vinstri og hægri miðast við keppandann. Blokkir eru í cm.")]
    [InlineData(new[] { Discipline.Bench }, "Dragið hring um ályftingu. Ef ekkert er merkt gildir Já. Blokkir eru í cm.")]
    public void EndsEachSheetWithHowToFillItIn(Discipline[] disciplines, string instruction)
    {
        // Arrange
        _api.Disciplines = disciplines;
        IRenderedComponent<MeetRacksPage> cut = RenderLoaded();

        // Act
        PressPrint(cut);

        // Assert
        cut.WaitForAssertion(() => cut.Find(".rs-sheet").LastElementChild!.TextContent.ShouldBe(instruction));
    }

    [Fact]
    public void DisablesPrinting_WhenTheMeetHasNoLifters()
    {
        // Arrange
        _api.Groups = [new RackGroup(11, 1, 1, [])];

        // Act
        IRenderedComponent<MeetRacksPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => PrintButton(cut).HasAttribute("disabled").ShouldBeTrue());
    }

    [Fact]
    public void PrintsTheLiftersAsReadWhenPressed_AndLeavesThePageAsItWas()
    {
        // Arrange
        _api.Groups = [new RackGroup(11, 1, 1, [Lifter("edda", "Edda", 3)]), new RackGroup(12, 2, 1, [Lifter("kjartan", "Kjartan", 5)])];
        IRenderedComponent<MeetRacksPage> cut = RenderLoaded();
        cut.FindAll(".rk-groups button").Single(b => b.TextContent == "Holl 2").Click();
        Field(cut, "Bekkpressustatíf, hæð, Kjartan").Change("500");
        cut.Find(".rk-search-input").Input("ed");
        _api.Groups = [new RackGroup(12, 2, 1, [Lifter("nyr", "Nýr", 9)])];

        // Act
        PressPrint(cut);

        // Assert
        Eventually.Assert(() => _print.VerifyInvoke("print"));
        cut.Find(".rs-lifters tbody tr").Children[1].TextContent.ShouldBe("Nýr");
        cut.Find(".rk-groups button[aria-pressed=true]").TextContent.ShouldBe("Holl 2");
        cut.Find(".rk-name").TextContent.ShouldBe("Kjartan");
        Field(cut, "Bekkpressustatíf, hæð, Kjartan").GetAttribute("value").ShouldBe("500");
        cut.Find(".rk-search-input").GetAttribute("value").ShouldBe("ed");
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden, "Forbidden", "Þú hefur ekki aðgang að undirbúningi þessa móts.")]
    [InlineData(HttpStatusCode.NotFound, "Meets.NotFound", "Mótið fannst ekki.")]
    [InlineData(HttpStatusCode.InternalServerError, "Unexpected", "Ekki tókst að sækja statífstillingarnar.")]
    public void PrintsNothing_AndSaysWhyUnderTheHeader_WhenTheReadBeforePrintingFails(HttpStatusCode status, string code, string message)
    {
        // Arrange
        IRenderedComponent<MeetRacksPage> cut = RenderLoaded();
        _api.LoadError = (status, code);

        // Act
        PressPrint(cut);

        // Assert
        cut.WaitForAssertion(() => cut.Find(".rk-header + [role=alert]").TextContent.ShouldBe(message));
        _print.Invocations.ShouldBeEmpty();
        cut.Find(".rk-name").TextContent.ShouldBe("Edda");
    }

    [Fact]
    public void RemovesTheFailedReadsMessage_AtTheNextPress()
    {
        // Arrange
        IRenderedComponent<MeetRacksPage> cut = RenderLoaded();
        _api.LoadError = (HttpStatusCode.InternalServerError, "Unexpected");
        PressPrint(cut);
        cut.WaitForAssertion(() => cut.Find("[role=alert]"));
        _api.LoadError = null;

        // Act
        PressPrint(cut);

        // Assert
        Eventually.Assert(() => _print.VerifyInvoke("print"));
        cut.FindAll("[role=alert]").ShouldBeEmpty();
    }

    [Fact]
    public void RemovesTheFailedReadsMessage_WhenThePageGoesToAnotherMeet()
    {
        // Arrange
        IRenderedComponent<MeetRacksPage> cut = RenderLoaded();
        _api.LoadError = (HttpStatusCode.InternalServerError, "Unexpected");
        PressPrint(cut);
        cut.WaitForAssertion(() => cut.Find("[role=alert]"));
        _api.LoadError = null;

        // Act
        cut.Render(parameters => parameters.Add(p => p.Slug, "other-meet"));

        // Assert
        cut.WaitForAssertion(() => cut.FindAll("[data-rack-lifter]").ShouldNotBeEmpty());
        cut.FindAll("[role=alert]").ShouldBeEmpty();
    }

    [Fact]
    public async Task PrintsNothing_WhenThePageHasGoneToAnotherMeetWhileTheReadRan()
    {
        // Arrange
        IRenderedComponent<MeetRacksPage> cut = RenderLoaded();
        TaskCompletionSource answer = new();
        _api.HoldNextLoad = answer.Task;
        Task press = PrintButton(cut).ClickAsync();
        cut.Render(parameters => parameters.Add(p => p.Slug, "other-meet"));

        // Act
        answer.SetResult();
        await press;

        // Assert
        _print.Invocations.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(false, Discipline.Squat)]
    [InlineData(true, Discipline.Deadlift)]
    public void PrintsNothing_WhenTheReadBeforePrintingHasNoLiftersOrNoRackLift(bool hasLifters, Discipline discipline)
    {
        // Arrange
        IRenderedComponent<MeetRacksPage> cut = RenderLoaded();
        _api.Groups = [new RackGroup(11, 1, 1, hasLifters ? [Lifter("edda", "Edda", 3)] : [])];
        _api.Disciplines = [discipline];

        // Act
        PressPrint(cut);

        // Assert
        Eventually.Assert(() => _api.Loads.ShouldBe(2));
        cut.WaitForAssertion(() => PrintButton(cut).HasAttribute("disabled").ShouldBe(!hasLifters));
        _print.Invocations.ShouldBeEmpty();
    }

    [Fact]
    public void AllowsPrintingAgain_WhenALaterReadHasLifters()
    {
        // Arrange
        IRenderedComponent<MeetRacksPage> cut = RenderLoaded();
        _api.Groups = [];
        PressPrint(cut);
        cut.WaitForAssertion(() => PrintButton(cut).HasAttribute("disabled").ShouldBeTrue());
        _api.Groups = [new RackGroup(11, 1, 1, [Lifter("edda", "Edda", 3)])];

        // Act
        Field(cut, "Bekkpressustatíf, hæð, Edda").Change("7");

        // Assert
        cut.WaitForAssertion(() => PrintButton(cut).HasAttribute("disabled").ShouldBeFalse());
    }

    [Fact]
    public void ReadsOnce_ForASecondPressWhileTheReadRuns()
    {
        // Arrange
        IRenderedComponent<MeetRacksPage> cut = RenderLoaded();
        TaskCompletionSource answer = new();
        _api.HoldNextLoad = answer.Task;
        PressPrint(cut);

        // Act
        PressPrint(cut);

        // Assert
        PrintButton(cut).GetAttribute("aria-disabled").ShouldBe("true");
        PrintButton(cut).HasAttribute("disabled").ShouldBeFalse();
        answer.SetResult();
        Eventually.Assert(() => _print.VerifyInvoke("print"));
        _api.Loads.ShouldBe(2);
    }

    [Fact]
    public async Task Removal_Succeeds_WhenTheCallToDisposeIsLost()
    {
        // Arrange
        BunitJSModuleInterop module = _context.JSInterop.SetupModule("./Features/Platforms/MeetRacksPage.razor.js");
        module.Mode = JSRuntimeMode.Loose;
        BunitJSModuleInterop keys = module.SetupModule(invocation => invocation.Identifier == "attach");
        keys.SetupVoid("dispose").SetCanceled();
        IRenderedComponent<MeetRacksPage> cut = RenderLoaded();
        await cut.WaitForAssertionAsync(() => module.VerifyInvoke("attach"));

        // Act
        Exception? thrown = await Record.ExceptionAsync(async () => await cut.Instance.DisposeAsync());

        // Assert
        thrown.ShouldBeNull();
    }

    private static RackLifter Lifter(string slug, string name, int? lotNo, RackSettings? settings = null, bool weighedIn = false) =>
        new(slug, name, lotNo, "Konur 63 kg", weighedIn, settings ?? RackSettings.None);

    private static IElement PrintButton(IRenderedComponent<MeetRacksPage> cut) =>
        cut.FindAll(".rk-header button").Single(b => b.TextContent == "Prenta eyðublað");

    private static void PressPrint(IRenderedComponent<MeetRacksPage> cut) => PrintButton(cut).Click();

    private static IReadOnlyList<string> SheetHeadings(IRenderedComponent<MeetRacksPage> cut) =>
        [.. cut.FindAll(".rs-group").Select(g => g.TextContent)];

    private static IElement Field(IRenderedComponent<MeetRacksPage> cut, string label) => cut.Find($"input[aria-label='{label}']");

    private static IElement Row(IRenderedComponent<MeetRacksPage> cut, string slug) => cut.Find($"[data-rack-lifter='{slug}']");

    private static IReadOnlyList<string?> FieldNames(IRenderedComponent<MeetRacksPage> cut) =>
        [.. cut.FindAll("[data-rack-lifter] [aria-label^=Hnébeygjustatíf], [data-rack-lifter] [aria-label^=Bekkpressustatíf]").Select(f => f.GetAttribute("aria-label"))];

    private static void Leave(IRenderedComponent<MeetRacksPage> cut, string label) => Field(cut, label).TriggerEvent("onfocusout", new FocusEventArgs());

    private static string? ValueOf(ChangeRackSettingCommand command) => command.Setting switch
    {
        RackSetting.SquatRackHeight => $"{command.Settings.SquatRackHeight}",
        RackSetting.SquatNote => command.Settings.SquatNote,
        RackSetting.BenchRackHeight => $"{command.Settings.BenchRackHeight}",
        RackSetting.BenchSafetyHeight => $"{command.Settings.BenchSafetyHeight}",
        RackSetting.BenchBlocksCm => $"{command.Settings.BenchBlocksCm}",
        _ => command.Settings.BenchNote,
    };

    private IRenderedComponent<MeetRacksPage> Render() =>
        _context.Render<MeetRacksPage>(parameters => parameters.Add(p => p.Slug, "test-meet"));

    private IRenderedComponent<MeetRacksPage> RenderLoaded()
    {
        IRenderedComponent<MeetRacksPage> cut = Render();
        cut.WaitForAssertion(() => cut.FindAll("[data-rack-lifter]").ShouldNotBeEmpty());
        return cut;
    }

    // Applies the saves it takes, as the page reads the settings again after them.
    private sealed class RacksApi : HttpMessageHandler
    {
        private readonly Lock _gate = new();
        private readonly List<(string Slug, ChangeRackSettingCommand Command)> _saves = [];

        internal IReadOnlyList<Discipline> Disciplines { get; set; } = Powerlifting;

        internal IReadOnlyList<RackGroup> Groups { get; set; } = [new RackGroup(11, 1, 1, [Lifter("edda", "Edda", 3)])];

        internal IReadOnlyList<RackLifter> Unplaced { get; set; } = [];

        internal (HttpStatusCode Status, string Code)? LoadError { get; set; }

        internal bool RefusesSaves { get; set; }

        internal Task? HoldFirstSave { get; set; }

        internal Task? HoldNextLoad { get; set; }

        internal int Loads { get; private set; }

        internal IReadOnlyList<(string Slug, ChangeRackSettingCommand Command)> Saves
        {
            get
            {
                lock (_gate)
                {
                    return [.. _saves];
                }
            }
        }

        internal void Apply(string slug, ChangeRackSettingCommand command)
        {
            RackLifter Change(RackLifter lifter) =>
                lifter.AthleteSlug == slug ? lifter with { Settings = lifter.Settings.With(command.Setting!.Value, command.Settings) } : lifter;

            Groups = [.. Groups.Select(g => g with { Lifters = [.. g.Lifters.Select(Change)] })];
            Unplaced = [.. Unplaced.Select(Change)];
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            const string Racks = "/meets/test-meet/preparation/racks";
            string path = request.RequestUri!.AbsolutePath.Replace("/meets/other-meet/", "/meets/test-meet/", StringComparison.Ordinal);

            if (path == "/meets/test-meet/management")
            {
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new MeetManagement(false, true, true, [], false, false)) };
            }

            if (request.Method == HttpMethod.Get && path == Racks)
            {
                Loads++;
                Task? heldLoad = HoldNextLoad;
                HoldNextLoad = null;

                if (heldLoad is not null)
                {
                    await heldLoad.WaitAsync(cancellationToken);
                }

                return LoadError is (HttpStatusCode status, string code)
                    ? new HttpResponseMessage(status) { Content = JsonContent.Create(new ErrorResponse(code, code)) }
                    : new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new MeetRacks("Íslandsmót", Disciplines, Groups, Unplaced)) };
            }

            if (request.Method != HttpMethod.Put || !path.StartsWith($"{Racks}/", StringComparison.Ordinal))
            {
                return new HttpResponseMessage(HttpStatusCode.NotFound);
            }

            string slug = path.Split('/')[^1];
            ChangeRackSettingCommand command = (await request.Content!.ReadFromJsonAsync<ChangeRackSettingCommand>(cancellationToken))!;
            bool isFirst;

            lock (_gate)
            {
                _saves.Add((slug, command));
                isFirst = _saves.Count == 1;
            }

            if (isFirst && HoldFirstSave is Task hold)
            {
                await hold.WaitAsync(cancellationToken);
            }

            if (RefusesSaves)
            {
                return new HttpResponseMessage(HttpStatusCode.Conflict) { Content = JsonContent.Create(new ErrorResponse(ErrorCodes.PreparationChanged, "Changed")) };
            }

            lock (_gate)
            {
                Apply(slug, command);
            }

            return new HttpResponseMessage(HttpStatusCode.NoContent);
        }
    }
}
