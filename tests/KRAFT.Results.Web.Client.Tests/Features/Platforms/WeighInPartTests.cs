using System.Net;
using System.Net.Http.Json;

using AngleSharp.Dom;

using Bunit;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.Web.Client.Features.Platforms;

using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Platforms;

public sealed class WeighInPartTests : IDisposable
{
    private const string OpenersWarning = "Bekkpressa: opnun vantar. Réttstöðulyfta: opnun vantar.";

    private static readonly Discipline[] Powerlifting = [Discipline.Squat, Discipline.Bench, Discipline.Deadlift];

    private readonly BunitContext _context = new();
    private readonly WeighInApi _api = new();
    private readonly HttpClient _httpClient;
    private readonly BunitJSModuleInterop _keys;
    private readonly BunitJSModuleInterop _print;
    private readonly ManualTimeProvider _time = new();

    public WeighInPartTests()
    {
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        _keys = _context.JSInterop.SetupModule("./Features/Platforms/WeighInPart.razor.js").SetupModule(invocation => invocation.Identifier == "attach");
        _keys.Mode = JSRuntimeMode.Loose;
        _print = _context.JSInterop.SetupModule("./Components/PrintSheets.razor.js").SetupModule(invocation => invocation.Identifier == "attach");
        _print.Mode = JSRuntimeMode.Loose;
        _context.Services.AddSingleton<TimeProvider>(_time);

        _httpClient = new HttpClient(_api) { BaseAddress = new Uri("https://api.example.com") };
        _context.Services.AddSingleton(_httpClient);
    }

    private static WeighInLifter ChangedElsewhere =>
        Weighed("a", "Ari", 1, "Karlar 83 kg", 73.4m, new Opener(Discipline.Squat, 197.5m), new Opener(Discipline.Bench, 120m));

    [Fact]
    public void ListsTheFirstGroupInTheOrderGiven_WithHowManyAreWeighed()
    {
        // Arrange
        _api.Current = new MeetWeighIn(
            "Íslandsmót",
            Powerlifting,
            [
                new WeighInGroup(11, 1, 1, [Weighed("hakon", "Hákon Leifsson", 1, "Karlar 74 kg", 73.4m, new Opener(Discipline.Squat, 197.5m), new Opener(Discipline.Bench, 120m)), Waiting("edda", "Edda Björk", 3, "Konur 63 kg", "63")]),
                new WeighInGroup(12, 2, 1, [Waiting("kjartan", "Kjartan", 5, "Karlar 83 kg", "83")]),
            ],
            [],
            []);

        // Act
        IRenderedComponent<WeighInPart> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".wi-header h2").TextContent.ShouldBe("Vigtun, holl 1"));
        cut.Find(".wi-header .wi-muted").TextContent.ShouldBe("1 af 2 vigtaðir, í röð eftir rásnúmeri");
        cut.FindAll(".wi-row .wi-name").Select(n => n.TextContent).ShouldBe(["Hákon Leifsson", "Edda Björk"]);
        cut.FindAll(".wi-row .wi-info")[0].TextContent.ShouldBe("Karlar 74 kg, vigtaði 73,40. Opnar á 197,5 / 120,0 / –");
        cut.FindAll(".wi-row .wi-info")[1].TextContent.ShouldBe("Konur 63 kg");
        cut.FindAll(".wi-row > button").Select(b => b.TextContent).ShouldBe(["Breyta"]);
        cut.FindAll(".wi-groups button").Select(b => b.TextContent).ShouldBe(["Holl 1", "Holl 2"]);
    }

    [Fact]
    public void ListsLiftersWithoutAGroupUnderAnHolls()
    {
        // Arrange
        _api.Current = new MeetWeighIn("Íslandsmót", Powerlifting, [new WeighInGroup(11, 1, 1, [])], [], [Waiting("seinn", "Seinn", null, "Karlar 93 kg", "93")]);
        IRenderedComponent<WeighInPart> cut = Render();
        cut.WaitForAssertion(() => cut.FindAll(".wi-groups button").Count.ShouldBe(2));

        // Act
        cut.FindAll(".wi-groups button").Single(b => b.TextContent == "Án holls").Click();

        // Assert
        cut.Find(".wi-header h2").TextContent.ShouldBe("Vigtun, án holls");
        cut.Find(".wi-row .wi-name").TextContent.ShouldBe("Seinn");
        cut.Find(".wi-row .wi-lot").TextContent.ShouldBe("–");
    }

    [Fact]
    public void SavesBodyWeightAndOpeners_InOneRequest()
    {
        // Arrange
        _api.Current = new MeetWeighIn("Íslandsmót", Powerlifting, [new WeighInGroup(11, 1, 1, [Waiting("edda", "Edda Björk", 3, "Konur 63 kg", "63")])], [], []);
        IRenderedComponent<WeighInPart> cut = Render();
        cut.WaitForAssertion(() => cut.Find("form.wi-form"));

        // Act
        Field(cut, "Líkamsþyngd").Change("62,35");
        Field(cut, "Hnébeygja, opnun").Change("100.5");
        Field(cut, "Réttstöðulyfta, opnun").Change("120");
        cut.Find("form.wi-form").Submit();

        // Assert
        Eventually.Assert(() => _api.Saved.ShouldHaveSingleItem().Slug.ShouldBe("edda"));
        WeighInCommand command = _api.Saved[0].Command;
        command.BodyWeight.ShouldBe(62.35m);
        command.Openers.ShouldBe([new Opener(Discipline.Squat, 100.5m), new Opener(Discipline.Deadlift, 120m)]);
    }

    [Fact]
    public void FillsTheFormWithWhatWasSaved_WhenChangingAWeighedLifter()
    {
        // Arrange
        WeighInLifter weighed = Weighed("hakon", "Hákon", 1, "Karlar 74 kg", 73.4m, new Opener(Discipline.Bench, 120m));
        _api.Current = new MeetWeighIn("Íslandsmót", Powerlifting, [new WeighInGroup(11, 1, 1, [weighed])], [], []);
        IRenderedComponent<WeighInPart> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".wi-row > button").TextContent.ShouldBe("Breyta"));

        // Act
        cut.Find(".wi-row > button").Click();

        // Assert
        Field(cut, "Líkamsþyngd").GetAttribute("value").ShouldBe("73,40");
        Field(cut, "Bekkpressa, opnun").GetAttribute("value").ShouldBe("120,0");
        Field(cut, "Hnébeygja, opnun").GetAttribute("value").ShouldBeNullOrEmpty();
    }

    [Fact]
    public void AsksForBodyWeightAndTheOpenersOfContestedLifts_WithoutRackFields()
    {
        // Arrange
        _api.Current = new MeetWeighIn("Íslandsmót", [Discipline.Squat, Discipline.Bench], [new WeighInGroup(11, 1, 1, [Waiting("a", "Ari", 1, "Karlar 83 kg", "83")])], [], []);

        // Act
        IRenderedComponent<WeighInPart> cut = Render();
        cut.WaitForAssertion(() => cut.Find("form.wi-form"));

        // Assert
        cut.FindAll(".wi-form input, .wi-form select, .wi-form [role=radiogroup]").Select(i => i.GetAttribute("aria-label")).ShouldBe(
            ["Líkamsþyngd", "Hnébeygja, opnun", "Bekkpressa, opnun"]);
        cut.Find(".wi-form").TextContent.ShouldNotContain("statíf");
    }

    [Fact]
    public void KeepsWhatWasTyped_AndShowsTheResultsPageMessage_WhenBodyWeightIsOutsideTheRegisteredClass()
    {
        // Arrange
        _api.Current = new MeetWeighIn("Íslandsmót", Powerlifting, [new WeighInGroup(11, 1, 1, [Waiting("edda", "Edda", 3, "Konur 63 kg", "63")])], [], []);
        _api.SaveError = ErrorCodes.MeetsOutsideRegisteredWeightClass;
        IRenderedComponent<WeighInPart> cut = Render();
        cut.WaitForAssertion(() => cut.Find("form.wi-form"));
        Field(cut, "Líkamsþyngd").Change("63,5");
        Field(cut, "Hnébeygja, opnun").Change("100");

        // Act
        cut.Find("form.wi-form").Submit();

        // Assert
        cut.WaitForAssertion(() => cut.Find("[role=alert]").TextContent.ShouldBe("63,50 kg er utan 63 kg flokks"));
        Field(cut, "Líkamsþyngd").GetAttribute("value").ShouldBe("63,5");
        Field(cut, "Hnébeygja, opnun").GetAttribute("value").ShouldBe("100");
    }

    [Fact]
    public void SendsNothing_WithoutABodyWeight()
    {
        // Arrange
        _api.Current = new MeetWeighIn("Íslandsmót", Powerlifting, [new WeighInGroup(11, 1, 1, [Waiting("edda", "Edda", 3, "Konur 63 kg", "63")])], [], []);
        IRenderedComponent<WeighInPart> cut = Render();
        cut.WaitForAssertion(() => cut.Find("form.wi-form"));

        // Act
        cut.Find("form.wi-form").Submit();

        // Assert
        cut.Find("[role=alert]").TextContent.ShouldBe("Sláðu inn líkamsþyngd.");
        _api.Saved.ShouldBeEmpty();
    }

    [Fact]
    public void OpensTheFirstUnweighedLifter_WithTheCursorInBodyWeight_WhenItLoads()
    {
        // Arrange
        _api.Current = OneGroup(Weighed("a", "Ari", 1, "Karlar 83 kg", 80m), Waiting("b", "Bjarni", 2), Waiting("c", "Cecil", 3));

        // Act
        IRenderedComponent<WeighInPart> cut = Render();

        // Assert
        cut.WaitForAssertion(() => OpenName(cut).ShouldBe("Bjarni"));
        Eventually.Assert(() => FocusCalls().ShouldBe([("focusField", "BodyWeight")]));
    }

    [Theory]
    [InlineData("Holl 2", "Cecil")]
    [InlineData("Án holls", "Seinn")]
    public void OpensTheFirstUnweighedLifter_WhenAGroupIsChosen(string button, string name)
    {
        // Arrange
        _api.Current = new MeetWeighIn(
            "Íslandsmót",
            Powerlifting,
            [new WeighInGroup(11, 1, 1, [Waiting("a", "Ari", 1)]), new WeighInGroup(12, 2, 1, [Waiting("c", "Cecil", 3)])],
            [],
            [Waiting("seinn", "Seinn", null)]);
        IRenderedComponent<WeighInPart> cut = RenderOpen("Ari");

        // Act
        GroupButton(cut, button).Click();

        // Assert
        OpenName(cut).ShouldBe(name);
        Eventually.Assert(() => FocusCalls().Count.ShouldBe(2));
        FocusCalls()[^1].ShouldBe(("focusField", "BodyWeight"));
    }

    [Theory]
    [InlineData("Ari", "Breyta")]
    [InlineData("Cecil", "Vigta")]
    public void OpensThatLifter_WithTheCursorInBodyWeight_WhenARowsButtonIsClicked(string name, string button)
    {
        // Arrange
        _api.Current = OneGroup(Weighed("a", "Ari", 1, "Karlar 83 kg", 80m), Waiting("b", "Bjarni", 2), Waiting("c", "Cecil", 3));
        IRenderedComponent<WeighInPart> cut = RenderOpen("Bjarni");
        IElement rowButton = RowButton(cut, name);
        rowButton.TextContent.ShouldBe(button);

        // Act
        rowButton.Click();

        // Assert
        OpenName(cut).ShouldBe(name);
        Eventually.Assert(() => FocusCalls().ShouldBe([("focusField", "BodyWeight"), ("focusField", "BodyWeight")]));
    }

    [Fact]
    public void OpensNoFormAndMovesNoFocus_InAGroupWhereEveryoneIsWeighed()
    {
        // Arrange
        _api.Current = OneGroup(Weighed("a", "Ari", 1, "Karlar 83 kg", 80m));

        // Act
        IRenderedComponent<WeighInPart> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".wi-row").Count.ShouldBe(1));
        cut.FindAll("form").ShouldBeEmpty();
        FocusCalls().ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Bjarni", "Cecil")]
    [InlineData("Cecil", "Ari")]
    public void OpensTheNextUnweighedLifter_AfterASave_GoingRoundOnceFromTheTop(string saved, string next)
    {
        // Arrange: the lifters before the one saved have not turned up.
        _api.Current = OneGroup(Waiting("a", "Ari", 1), Waiting("b", "Bjarni", 2), Waiting("c", "Cecil", 3));
        IRenderedComponent<WeighInPart> cut = RenderOpen("Ari");

        if (saved != "Ari")
        {
            RowButton(cut, saved).Click();
        }

        // Act
        Save(cut, "80");

        // Assert
        cut.WaitForAssertion(() => OpenName(cut).ShouldBe(next));
        Eventually.Assert(() => FocusCalls()[^1].ShouldBe(("focusField", "BodyWeight")));
        Field(cut, "Líkamsþyngd").GetAttribute("value").ShouldBeNullOrEmpty();
    }

    [Fact]
    public void PassesByAWeighedLifter_AfterASave()
    {
        // Arrange
        _api.Current = OneGroup(Waiting("a", "Ari", 1), Weighed("b", "Bjarni", 2, "Karlar 83 kg", 80m), Waiting("c", "Cecil", 3));
        IRenderedComponent<WeighInPart> cut = RenderOpen("Ari");

        // Act
        Save(cut, "80");

        // Assert
        cut.WaitForAssertion(() => OpenName(cut).ShouldBe("Cecil"));
    }

    [Fact]
    public void TakesWhoIsUnweighed_FromTheListReadAfterTheSave()
    {
        // Arrange
        _api.Current = OneGroup(Waiting("a", "Ari", 1), Waiting("b", "Bjarni", 2), Waiting("c", "Cecil", 3));
        IRenderedComponent<WeighInPart> cut = RenderOpen("Ari");
        _api.Current = OneGroup(Waiting("a", "Ari", 1), Weighed("b", "Bjarni", 2, "Karlar 83 kg", 80m), Waiting("c", "Cecil", 3));

        // Act
        Save(cut, "80");

        // Assert
        cut.WaitForAssertion(() => OpenName(cut).ShouldBe("Cecil"));
    }

    [Theory]
    [InlineData("Holl 1")]
    [InlineData("Án holls")]
    public void FocusesThePressedGroupButton_WhenNobodyIsLeftUnweighed(string button)
    {
        // Arrange
        WeighInLifter lifter = Waiting("a", "Ari", 1);
        _api.Current = button == "Holl 1" ? OneGroup(lifter) : new MeetWeighIn("Íslandsmót", Powerlifting, [], [], [lifter]);
        IRenderedComponent<WeighInPart> cut = RenderOpen("Ari");

        // Act
        Save(cut, "80");

        // Assert
        Eventually.Assert(() => FocusCalls()[^1].ShouldBe(("focusGroup", null)));
        cut.FindAll("form").ShouldBeEmpty();
        GroupButton(cut, button).GetAttribute("aria-pressed").ShouldBe("true");
    }

    [Fact]
    public void ClosesTheFormAndFocusesBreyta_WhenAWeighedLifterIsSaved()
    {
        // Arrange
        _api.Current = OneGroup(Weighed("a", "Ari", 1, "Karlar 83 kg", 80m), Waiting("b", "Bjarni", 2));
        IRenderedComponent<WeighInPart> cut = RenderOpen("Bjarni");
        RowButton(cut, "Ari").Click();

        // Act
        Save(cut, "81");

        // Assert
        Eventually.Assert(() => FocusCalls()[^1].ShouldBe(("focusRow", "a")));
        cut.FindAll("form").ShouldBeEmpty();
        RowButton(cut, "Ari").TextContent.ShouldBe("Breyta");
    }

    [Theory]
    [InlineData("a", "Ari", "Breyta")]
    [InlineData("b", "Bjarni", "Vigta")]
    public void ClosesTheFormAndFocusesTheRowsButton_OnHaettaVid(string slug, string name, string button)
    {
        // Arrange
        _api.Current = OneGroup(Weighed("a", "Ari", 1, "Karlar 83 kg", 80m), Waiting("b", "Bjarni", 2));
        IRenderedComponent<WeighInPart> cut = RenderOpen("Bjarni");

        if (name == "Ari")
        {
            RowButton(cut, name).Click();
        }

        // Act
        cut.FindAll("form button").Single(b => b.TextContent == "Hætta við").Click();

        // Assert
        cut.FindAll("form").ShouldBeEmpty();
        RowButton(cut, name).TextContent.ShouldBe(button);
        Eventually.Assert(() => FocusCalls()[^1].ShouldBe(("focusRow", slug)));
    }

    [Theory]
    [InlineData("", "", "Líkamsþyngd", "Sláðu inn líkamsþyngd.")]
    [InlineData("abc", "0", "Líkamsþyngd", "Þyngd verður að vera tala yfir núlli.")]
    [InlineData("80", "abc", "Hnébeygja, opnun", "Þyngd verður að vera tala yfir núlli.")]
    [InlineData("80", "0", "Hnébeygja, opnun", "Þyngd verður að vera tala yfir núlli.")]
    public void ShowsTheMessageUnderTheFirstFieldAtFault_AndSendsNothing(string bodyWeight, string squat, string field, string message)
    {
        // Arrange
        _api.Current = OneGroup(Waiting("a", "Ari", 1));
        IRenderedComponent<WeighInPart> cut = RenderOpen("Ari");
        Field(cut, "Hnébeygja, opnun").Change(squat);
        Field(cut, "Bekkpressa, opnun").Change("-1");

        // Act
        Save(cut, bodyWeight);

        // Assert
        ShouldBeAtFault(cut, field, message);
        _api.Saved.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(ErrorCodes.MeetsOutsideRegisteredWeightClass, "84,30 kg er utan 83 kg flokks")]
    [InlineData("Meets.NoMatchingWeightCategory", "Enginn þyngdarflokkur passar við þessa líkamsþyngd.")]
    [InlineData("BodyWeight.MustBePositive", "Ekki gild þyngd")]
    public void ShowsARefusalAboutBodyWeight_UnderBodyWeight(string code, string message)
    {
        // Arrange
        _api.Current = OneGroup(Waiting("a", "Ari", 1));
        _api.SaveError = code;
        IRenderedComponent<WeighInPart> cut = RenderOpen("Ari");

        // Act
        Save(cut, "84,3");

        // Assert
        ShouldBeAtFault(cut, "Líkamsþyngd", message);
        Field(cut, "Líkamsþyngd").GetAttribute("value").ShouldBe("84,3");
    }

    [Theory]
    [InlineData("Meets.AthleteAlreadyRegistered")]
    [InlineData(ErrorCodes.WeighInOpenerMustBePositive)]
    [InlineData(ErrorCodes.WeighInLiftNotContested)]
    [InlineData(ErrorCodes.PreparationChanged)]
    [InlineData("Unexpected")]
    public void ShowsARefusalThatNamesNoField_AboveTheButtons_WithoutMovingFocus(string code)
    {
        // Arrange
        _api.Current = OneGroup(Waiting("a", "Ari", 1));
        _api.SaveError = code;
        IRenderedComponent<WeighInPart> cut = RenderOpen("Ari");

        // Act
        Save(cut, "80");

        // Assert
        ShouldBeAboveTheButtons(cut);
        FocusCalls().Count.ShouldBe(1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ShowsThatTheSaveFailed_WithoutAConnectionOrAnAnswerInTime(bool timedOut)
    {
        // Arrange
        _api.Current = OneGroup(Waiting("a", "Ari", 1));
        _api.SaveException = timedOut ? new TaskCanceledException() : new HttpRequestException();
        IRenderedComponent<WeighInPart> cut = RenderOpen("Ari");

        // Act
        Save(cut, "80");

        // Assert
        ShouldBeAboveTheButtons(cut);
        cut.Find("[role=alert]").TextContent.ShouldBe("Ekki tókst að vista. Reyndu aftur.");
    }

    [Fact]
    public void RemovesAFieldsMessage_OnlyWhenThatFieldIsChanged()
    {
        // Arrange
        _api.Current = OneGroup(Waiting("a", "Ari", 1));
        _api.SaveError = ErrorCodes.MeetsOutsideRegisteredWeightClass;
        IRenderedComponent<WeighInPart> cut = RenderOpen("Ari");
        Save(cut, "84,3");
        cut.WaitForAssertion(() => cut.Find(".wi-field-error"));

        // Act and assert
        Field(cut, "Líkamsþyngd").Change("84,3");
        Field(cut, "Hnébeygja, opnun").Change("100");
        Field(cut, "Líkamsþyngd").GetAttribute("aria-invalid").ShouldBe("true");

        Field(cut, "Líkamsþyngd").Change("82,3");
        cut.FindAll("[role=alert]").ShouldBeEmpty();
        Field(cut, "Líkamsþyngd").HasAttribute("aria-invalid").ShouldBeFalse();
        Field(cut, "Líkamsþyngd").HasAttribute("aria-describedby").ShouldBeFalse();
    }

    [Fact]
    public void RemovesTheMessage_AtTheNextSave()
    {
        // Arrange
        _api.Current = OneGroup(Waiting("a", "Ari", 1), Waiting("b", "Bjarni", 2));
        _api.SaveError = "Unexpected";
        IRenderedComponent<WeighInPart> cut = RenderOpen("Ari");
        Save(cut, "80");
        cut.WaitForAssertion(() => cut.Find("[role=alert]"));
        _api.SaveError = null;

        // Act
        cut.Find("form.wi-form").Submit();

        // Assert
        cut.WaitForAssertion(() => OpenName(cut).ShouldBe("Bjarni"));
        cut.FindAll("[role=alert]").ShouldBeEmpty();
    }

    [Fact]
    public void SavesOnce_AndIgnoresEveryButton_WhileASaveIsRunning()
    {
        // Arrange
        _api.Current = new MeetWeighIn(
            "Íslandsmót",
            Powerlifting,
            [new WeighInGroup(11, 1, 1, [Waiting("a", "Ari", 1), Waiting("b", "Bjarni", 2)]), new WeighInGroup(12, 2, 1, [])],
            [],
            []);
        IRenderedComponent<WeighInPart> cut = RenderOpen("Ari");
        TaskCompletionSource answer = new();
        _api.Hold = answer.Task;
        Save(cut, "80");

        // Act
        cut.Find("form.wi-form").Submit();
        cut.FindAll("form button").Single(b => b.TextContent == "Hætta við").Click();
        GroupButton(cut, "Holl 2").Click();
        RowButton(cut, "Bjarni").Click();

        // Assert
        OpenName(cut).ShouldBe("Ari");
        cut.FindAll("form input").ShouldAllBe(i => i.HasAttribute("readonly"));
        cut.FindAll("form button").ShouldAllBe(b => b.GetAttribute("aria-disabled") == "true" && !b.HasAttribute("disabled"));
        answer.SetResult();
        cut.WaitForAssertion(() => OpenName(cut).ShouldBe("Bjarni"));
        _api.Saved.ShouldHaveSingleItem();
    }

    [Fact]
    public void PutsTheButtonsAfterTheFields_WithTheKeyHints()
    {
        // Arrange
        _api.Current = OneGroup(Waiting("a", "Ari", 1));

        // Act
        IRenderedComponent<WeighInPart> cut = RenderOpen("Ari");

        // Assert
        cut.FindAll("form input, form button").Select(e => e.GetAttribute("aria-label") ?? e.TextContent).ShouldBe(
            ["Líkamsþyngd", "Hnébeygja, opnun", "Bekkpressa, opnun", "Réttstöðulyfta, opnun", "Skrá vigtun", "Hætta við"]);
        cut.FindAll("form .wi-hints > span").Select(s => s.TextContent).ShouldBe(
            ["Enter næsti reitur", "Shift Enter fyrri reitur", "Ctrl Enter skrá vigtun"]);
        cut.FindAll("form .wi-hints kbd").Select(k => k.TextContent).ShouldBe(["Enter", "Shift", "Enter", "Ctrl", "Enter"]);
    }

    [Fact]
    public void ShowsTheWarningAboveTheButtons_AndAsksToSaveAnyway_KeepingWhatWasTypedAndTheFocus()
    {
        // Arrange
        _api.Current = OneGroup(Waiting("a", "Ari", 1));

        // Act
        IRenderedComponent<WeighInPart> cut = Warned();

        // Assert
        cut.Find("[role=alert]").TextContent.ShouldBe(OpenersWarning);
        ShouldBeAboveTheButtons(cut);
        SubmitText(cut).ShouldBe("Skrá vigtun samt");
        Field(cut, "Líkamsþyngd").GetAttribute("value").ShouldBe("80,5");
        Field(cut, "Hnébeygja, opnun").GetAttribute("value").ShouldBe("100");
        FocusCalls().Count.ShouldBe(1);
    }

    [Fact]
    public void SendsTheSameWeighInConfirmed_AfterAWarning_AndOpensTheNextLifter()
    {
        // Arrange
        _api.Current = OneGroup(Waiting("a", "Ari", 1), Waiting("b", "Bjarni", 2));
        IRenderedComponent<WeighInPart> cut = Warned();

        // Act
        cut.Find("form.wi-form").Submit();

        // Assert
        cut.WaitForAssertion(() => OpenName(cut).ShouldBe("Bjarni"));
        WeighInCommand command = _api.Saved.ShouldHaveSingleItem().Command;
        command.Confirmed.ShouldBeTrue();
        command.BodyWeight.ShouldBe(80.5m);
        command.Openers.ShouldBe([new Opener(Discipline.Squat, 100m)]);
        cut.FindAll("[role=alert]").ShouldBeEmpty();
        SubmitText(cut).ShouldBe("Skrá vigtun");
    }

    [Theory]
    [InlineData("Líkamsþyngd", "81", true)]
    [InlineData("Hnébeygja, opnun", "102,5", true)]
    [InlineData("Bekkpressa, opnun", "60", true)]
    [InlineData("Líkamsþyngd", "81", false)]
    public void TakesTheWarningAway_WhenAFieldsTextIsChanged(string label, string text, bool whileTyping)
    {
        // Arrange
        _api.Current = OneGroup(Waiting("a", "Ari", 1));
        IRenderedComponent<WeighInPart> cut = Warned();

        // Act
        if (whileTyping)
        {
            Field(cut, label).Input(text);
        }
        else
        {
            Field(cut, label).Change(text);
        }

        // Assert
        cut.FindAll("[role=alert]").ShouldBeEmpty();
        SubmitText(cut).ShouldBe("Skrá vigtun");
        Field(cut, label).Change(text);
        cut.Find("form.wi-form").Submit();
        Eventually.Assert(() => _api.Sent.Count.ShouldBe(2));
        _api.Sent[1].Confirmed.ShouldBeFalse();
    }

    [Fact]
    public void KeepsTheWarning_ForEventsThatLeaveTheTextAsItWasRefused()
    {
        // Arrange
        _api.Current = OneGroup(Waiting("a", "Ari", 1));
        IRenderedComponent<WeighInPart> cut = Warned();

        // Act
        Field(cut, "Hnébeygja, opnun").Input("100");
        Field(cut, "Hnébeygja, opnun").Change("100");

        // Assert
        cut.Find("[role=alert]").TextContent.ShouldBe(OpenersWarning);
        SubmitText(cut).ShouldBe("Skrá vigtun samt");
    }

    [Theory]
    [InlineData("Hætta við")]
    [InlineData("Bjarni")]
    public void ForgetsTheWarning_WhenTheFormIsClosedOrAnotherLiftersOpened(string leaveBy)
    {
        // Arrange
        _api.Current = OneGroup(Waiting("a", "Ari", 1), Waiting("b", "Bjarni", 2));
        IRenderedComponent<WeighInPart> cut = Warned();

        // Act
        if (leaveBy == "Bjarni")
        {
            RowButton(cut, leaveBy).Click();
        }
        else
        {
            cut.FindAll("form button").Single(b => b.TextContent == leaveBy).Click();
            RowButton(cut, "Bjarni").Click();
        }

        // Assert
        cut.FindAll("[role=alert]").ShouldBeEmpty();
        SubmitText(cut).ShouldBe("Skrá vigtun");
        Save(cut, "80");
        Eventually.Assert(() => _api.Sent.Count.ShouldBe(2));
        _api.Sent[1].Confirmed.ShouldBeFalse();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReplacesTheWarning_WhenTheConfirmedSaveFails(bool noAnswer)
    {
        // Arrange
        _api.Current = OneGroup(Waiting("a", "Ari", 1));
        IRenderedComponent<WeighInPart> cut = Warned();
        _api.SaveError = noAnswer ? null : ErrorCodes.PreparationChanged;
        _api.SaveException = noAnswer ? new HttpRequestException() : null;

        // Act
        cut.Find("form.wi-form").Submit();

        // Assert
        cut.WaitForAssertion(() => cut.Find("[role=alert]").TextContent.ShouldNotBe(OpenersWarning));
        ShouldBeAboveTheButtons(cut);
        SubmitText(cut).ShouldBe("Skrá vigtun");
        _api.SaveError = null;
        _api.SaveException = null;
        cut.Find("form.wi-form").Submit();
        cut.WaitForAssertion(() => cut.Find("[role=alert]").TextContent.ShouldBe(OpenersWarning));
        _api.Sent[^1].Confirmed.ShouldBeFalse();
    }

    [Fact]
    public void ShowsLockedOpenersAsText_WithTheRestAsFields()
    {
        // Arrange
        _api.Current = OneGroup(Locked("a", "Ari", platform: 2, [Discipline.Squat, Discipline.Bench], new Opener(Discipline.Squat, 120m), new Opener(Discipline.Bench, 62.25m)));

        // Act
        IRenderedComponent<WeighInPart> cut = RenderBreyta("Ari");

        // Assert
        LockedTexts(cut).ShouldBe([("Hnébeygja, opnun", "120,0"), ("Bekkpressa, opnun", "62,25")]);
        FieldLabels(cut).ShouldBe(["Líkamsþyngd", "Réttstöðulyfta, opnun"]);
        cut.Find("form .wi-started").TextContent.ShouldBe("Keppni er hafin á pallinum. Skráðri opnun er breytt á síðunni Pallur 2.");
        IElement link = cut.Find("form .wi-started a");
        link.TextContent.ShouldBe("Pallur 2");
        link.GetAttribute("href").ShouldBe("/meets/test-meet/platforms/2");
    }

    [Fact]
    public void ShowsNoLineAboutThePlatform_WhenOpenersAreLockedWithoutOne()
    {
        // Arrange
        _api.Current = OneGroup(Locked("a", "Ari", platform: null, [Discipline.Squat], new Opener(Discipline.Squat, 120m), new Opener(Discipline.Bench, 60m)));

        // Act
        IRenderedComponent<WeighInPart> cut = RenderBreyta("Ari");

        // Assert
        LockedTexts(cut).ShouldBe([("Hnébeygja, opnun", "120,0")]);
        Field(cut, "Bekkpressa, opnun").GetAttribute("value").ShouldBe("60,0");
        cut.FindAll(".wi-started").ShouldBeEmpty();
    }

    [Fact]
    public void ShowsNoLineAboutThePlatform_WhenNoOpenerIsLockedOnAStartedOne()
    {
        // Arrange
        _api.Current = OneGroup(Waiting("a", "Ari", 1) with { StartedPlatform = 1 });

        // Act
        IRenderedComponent<WeighInPart> cut = RenderOpen("Ari");

        // Assert
        cut.FindAll(".wi-started").ShouldBeEmpty();
        FieldLabels(cut).Count.ShouldBe(4);
    }

    [Fact]
    public void LeavesLockedOpenersOutOfTheRequest()
    {
        // Arrange
        _api.Current = OneGroup(Locked("a", "Ari", platform: 1, [Discipline.Squat, Discipline.Bench], new Opener(Discipline.Squat, 120m), new Opener(Discipline.Bench, 60m)));
        IRenderedComponent<WeighInPart> cut = RenderBreyta("Ari");
        Field(cut, "Réttstöðulyfta, opnun").Change("150");

        // Act
        Save(cut, "81,5");

        // Assert
        Eventually.Assert(() => _api.Saved.ShouldHaveSingleItem());
        _api.Saved[0].Command.BodyWeight.ShouldBe(81.5m);
        _api.Saved[0].Command.Openers.ShouldBe([new Opener(Discipline.Deadlift, 150m)]);
    }

    [Fact]
    public void ShowsWhatIsLockedAndKeepsTheRestAsTyped_WhenLiftingStartedWhileTheFormWasOpen()
    {
        // Arrange
        IRenderedComponent<WeighInPart> cut = RefusedAsLocked(readFails: false);

        // Assert
        cut.WaitForAssertion(() => LockedTexts(cut).ShouldBe([("Hnébeygja, opnun", "120,0"), ("Bekkpressa, opnun", "60,0")]));
        cut.Find("form .wi-started a").GetAttribute("href").ShouldBe("/meets/test-meet/platforms/1");
        Field(cut, "Líkamsþyngd").GetAttribute("value").ShouldBe("81,5");
        Field(cut, "Réttstöðulyfta, opnun").GetAttribute("value").ShouldBe("150");
        ShouldBeAboveTheButtons(cut);
        cut.Find("[role=alert]").TextContent.ShouldBe("Keppni hófst á meðan formið var opið. Skráðar opnanir héldust óbreyttar og ekkert var vistað.");
        FocusCalls().ShouldBe([("focusField", "BodyWeight"), ("focusField", "BodyWeight")]);
    }

    [Fact]
    public void SavesWithoutTheLockedOpeners_WhenSavedAgainAfterTheyLocked()
    {
        // Arrange
        IRenderedComponent<WeighInPart> cut = RefusedAsLocked(readFails: false);
        cut.WaitForAssertion(() => LockedTexts(cut).Count.ShouldBe(2));
        _api.SaveError = null;

        // Act
        cut.Find("form.wi-form").Submit();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll("form").ShouldBeEmpty());
        WeighInCommand command = _api.Saved.ShouldHaveSingleItem().Command;
        command.BodyWeight.ShouldBe(81.5m);
        command.Openers.ShouldBe([new Opener(Discipline.Deadlift, 150m)]);
    }

    [Fact]
    public void KeepsTheFormAndTheMessage_WhenTheLifterCannotBeReadAfterTheOpenersLocked()
    {
        // Arrange
        IRenderedComponent<WeighInPart> cut = RefusedAsLocked(readFails: true);

        // Assert
        ShouldBeAboveTheButtons(cut);
        cut.Find("[role=alert]").TextContent.ShouldStartWith("Keppni hófst á meðan formið var opið.");
        Field(cut, "Hnébeygja, opnun").GetAttribute("value").ShouldBe("125");
        Field(cut, "Líkamsþyngd").GetAttribute("value").ShouldBe("81,5");

        // Act: the next save is refused the same way, and the list can be read again.
        _api.LoadFails = false;
        cut.Find("form.wi-form").Submit();

        // Assert
        cut.WaitForAssertion(() => LockedTexts(cut).Count.ShouldBe(2));
    }

    [Fact]
    public void FollowsTheLifterToTheirNewGroup_WhenTheMoveLockedTheOpeners()
    {
        // Arrange
        WeighInLifter free = Locked("a", "Ari", platform: null, [], new Opener(Discipline.Squat, 120m));
        _api.Current = new MeetWeighIn("Íslandsmót", Powerlifting, [new WeighInGroup(11, 1, 1, []), new WeighInGroup(12, 2, 1, [free])], [], []);
        IRenderedComponent<WeighInPart> cut = Render();
        cut.WaitForAssertion(() => GroupButton(cut, "Holl 2"));
        GroupButton(cut, "Holl 2").Click();
        RowButton(cut, "Ari").Click();
        Field(cut, "Hnébeygja, opnun").Change("125");
        _api.SaveError = ErrorCodes.WeighInOpenersLocked;
        WeighInLifter moved = free with { LockedOpeners = [Discipline.Squat], StartedPlatform = 1 };
        _api.Current = new MeetWeighIn("Íslandsmót", Powerlifting, [new WeighInGroup(11, 1, 1, [moved]), new WeighInGroup(12, 2, 1, [])], [], []);

        // Act
        cut.Find("form.wi-form").Submit();

        // Assert
        cut.WaitForAssertion(() => LockedTexts(cut).ShouldBe([("Hnébeygja, opnun", "120,0")]));
        GroupButton(cut, "Holl 1").GetAttribute("aria-pressed").ShouldBe("true");
    }

    [Fact]
    public void GivesAnOpenerNoLongerLocked_ItsSavedValueInAField()
    {
        // Arrange
        WeighInLifter locked = Locked("a", "Ari", platform: 1, [Discipline.Squat, Discipline.Bench], new Opener(Discipline.Squat, 120m), new Opener(Discipline.Bench, 60m));
        _api.Current = OneGroup(locked);
        IRenderedComponent<WeighInPart> cut = RenderBreyta("Ari");
        _api.SaveError = ErrorCodes.WeighInOpenersLocked;
        _api.Current = OneGroup(locked with { Openers = [new Opener(Discipline.Squat, 122.5m), new Opener(Discipline.Bench, 60m)], LockedOpeners = [Discipline.Bench], StartedPlatform = null });

        // Act
        Save(cut, "81,5");

        // Assert
        cut.WaitForAssertion(() => Field(cut, "Hnébeygja, opnun").GetAttribute("value").ShouldBe("122,5"));
        LockedTexts(cut).ShouldBe([("Bekkpressa, opnun", "60,0")]);
    }

    [Fact]
    public void SendsTheWeighInTheFormWasOpenedWith_LockedOpenersIncluded()
    {
        // Arrange
        Opener[] saved = [new(Discipline.Squat, 120m), new(Discipline.Bench, 60m)];
        _api.Current = OneGroup(Locked("a", "Ari", platform: 1, [Discipline.Squat], saved));
        IRenderedComponent<WeighInPart> cut = RenderBreyta("Ari");
        Field(cut, "Bekkpressa, opnun").Change("65");

        // Act
        Save(cut, "81,5");

        // Assert
        Eventually.Assert(() => _api.Sent.ShouldHaveSingleItem());
        ShouldHaveSeen(_api.Sent[0], 80m, saved);
    }

    [Fact]
    public void SendsThatNothingWasSaved_ForALifterNotWeighedIn_AlsoAfterAWarning()
    {
        // Arrange
        _api.Current = OneGroup(Waiting("a", "Ari", 1));
        IRenderedComponent<WeighInPart> cut = Warned();

        // Act
        cut.Find("form.wi-form").Submit();

        // Assert
        Eventually.Assert(() => _api.Sent.Count.ShouldBe(2));
        ShouldHaveSeen(_api.Sent[0], null);
        ShouldHaveSeen(_api.Sent[1], null);
    }

    [Fact]
    public void ShowsWhatIsSavedNow_KeepingWhatWasTyped_WithTheCursorInBodyWeight_WhenTheWeighInHasChanged()
    {
        // Act
        IRenderedComponent<WeighInPart> cut = RefusedAsChanged(ChangedElsewhere);

        // Assert
        ShouldBeAboveTheButtons(cut);
        cut.Find("[role=alert]").TextContent.ShouldBe("Vigtuninni var breytt á meðan formið var opið og ekkert var vistað. Skráð núna: 73,40 kg, opnar á 197,5 / 120,0 / –.");
        ShouldHoldWhatWasTyped(cut);
        SubmitText(cut).ShouldBe("Skrá vigtun");
        Eventually.Assert(() => FocusCalls().ShouldBe([("focusField", "BodyWeight"), ("focusField", "BodyWeight")]));
    }

    [Fact]
    public void SaysThatNoWeighInIsSaved_WhenTheLifterIsNoLongerWeighedIn()
    {
        // Act
        IRenderedComponent<WeighInPart> cut = RefusedAsChanged(Waiting("a", "Ari", 1));

        // Assert
        ShouldBeAboveTheButtons(cut);
        cut.Find("[role=alert]").TextContent.ShouldBe("Vigtuninni var breytt á meðan formið var opið og ekkert var vistað. Engin vigtun er skráð núna.");
        ShouldHoldWhatWasTyped(cut);

        // Act
        cut.Find("form.wi-form").Submit();

        // Assert
        Eventually.Assert(() => _api.Sent.Count.ShouldBe(2));
        ShouldHaveSeen(_api.Sent[1], null);
    }

    [Fact]
    public void ComparesAgainstTheSameWeighIn_WhenTheListCannotBeReadAfterItChanged()
    {
        // Act
        IRenderedComponent<WeighInPart> cut = RefusedAsChanged(ChangedElsewhere, readFails: true);

        // Assert
        ShouldBeAboveTheButtons(cut);
        cut.Find("[role=alert]").TextContent.ShouldBe("Vigtuninni var breytt á meðan formið var opið og ekkert var vistað.");
        ShouldHoldWhatWasTyped(cut);

        // Act
        cut.Find("form.wi-form").Submit();

        // Assert
        Eventually.Assert(() => _api.Sent.Count.ShouldBe(2));
        ShouldHaveSeen(_api.Sent[0], 80m, new Opener(Discipline.Squat, 120m));
        ShouldHaveSeen(_api.Sent[1], 80m, new Opener(Discipline.Squat, 120m));
    }

    [Fact]
    public void SavesWhatIsTyped_WhenSavedAgainAfterTheMessage()
    {
        // Arrange
        IRenderedComponent<WeighInPart> cut = RefusedAsChanged(ChangedElsewhere);
        _api.SaveError = null;

        // Act
        cut.Find("form.wi-form").Submit();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll("form").ShouldBeEmpty());
        WeighInCommand command = _api.Saved.ShouldHaveSingleItem().Command;
        command.BodyWeight.ShouldBe(81.5m);
        command.Openers.ShouldBe([new Opener(Discipline.Squat, 125m), new Opener(Discipline.Deadlift, 150m)]);
        ShouldHaveSeen(command, 73.4m, [.. ChangedElsewhere.Openers]);
    }

    [Fact]
    public void OpensTheNextUnweighedLifter_AfterTheSecondSaveOfAFirstWeighInMadeElsewhereToo()
    {
        // Arrange
        WeighInLifter next = Waiting("b", "Bjarni", 2);
        _api.Current = OneGroup(Waiting("a", "Ari", 1), next);
        IRenderedComponent<WeighInPart> cut = RenderOpen("Ari");
        _api.Current = OneGroup(ChangedElsewhere, next);
        _api.SaveError = ErrorCodes.WeighInChanged;
        Save(cut, "81,5");
        cut.WaitForAssertion(() => cut.Find("[role=alert]"));
        _api.SaveError = null;

        // Act
        cut.Find("form.wi-form").Submit();

        // Assert
        cut.WaitForAssertion(() => OpenName(cut).ShouldBe("Bjarni"));
    }

    [Fact]
    public void FollowsTheLifterAndTakesOverTheLocks_WhenTheWeighInHasChanged()
    {
        // Arrange
        WeighInLifter before = Locked("a", "Ari", platform: 1, [Discipline.Bench], new Opener(Discipline.Squat, 120m), new Opener(Discipline.Bench, 60m));
        _api.Current = Meet([Group(11, 1, before), Group(12, 2)], []);
        IRenderedComponent<WeighInPart> cut = RenderBreyta("Ari");
        Field(cut, "Réttstöðulyfta, opnun").Change("150");
        WeighInLifter moved = before with { Openers = [new Opener(Discipline.Squat, 122.5m), new Opener(Discipline.Bench, 62.5m)], LockedOpeners = [Discipline.Squat] };
        _api.Current = Meet([Group(11, 1), Group(12, 2, moved)], []);
        _api.SaveError = ErrorCodes.WeighInChanged;

        // Act
        Save(cut, "81,5");

        // Assert
        cut.WaitForAssertion(() => LockedTexts(cut).ShouldBe([("Hnébeygja, opnun", "122,5")]));
        GroupButton(cut, "Holl 2").GetAttribute("aria-pressed").ShouldBe("true");
        Field(cut, "Bekkpressa, opnun").GetAttribute("value").ShouldBe("62,5");
        Field(cut, "Réttstöðulyfta, opnun").GetAttribute("value").ShouldBe("150");
        cut.Find("[role=alert]").TextContent.ShouldEndWith("Skráð núna: 80,00 kg, opnar á 122,5 / 62,5 / –.");
    }

    [Fact]
    public void ComparesAgainstWhatWasReadBefore_ExceptAnOpenerFreedSince_AfterTheOpenersLocked()
    {
        // Arrange
        WeighInLifter before = Locked("a", "Ari", platform: 1, [Discipline.Squat], new Opener(Discipline.Squat, 120m), new Opener(Discipline.Bench, 60m));
        _api.Current = OneGroup(before);
        IRenderedComponent<WeighInPart> cut = RenderBreyta("Ari");
        _api.SaveError = ErrorCodes.WeighInOpenersLocked;
        _api.Current = OneGroup(before with
        {
            BodyWeight = 79m,
            Openers = [new Opener(Discipline.Squat, 122.5m), new Opener(Discipline.Bench, 65m), new Opener(Discipline.Deadlift, 140m)],
            LockedOpeners = [Discipline.Bench],
        });
        Save(cut, "81,5");
        cut.WaitForAssertion(() => Field(cut, "Hnébeygja, opnun").GetAttribute("value").ShouldBe("122,5"));

        // Act
        cut.Find("form.wi-form").Submit();

        // Assert
        Eventually.Assert(() => _api.Sent.Count.ShouldBe(2));
        ShouldHaveSeen(_api.Sent[1], 80m, new Opener(Discipline.Bench, 60m), new Opener(Discipline.Squat, 122.5m));
    }

    [Fact]
    public void PutsThePrintButtonAfterTheCounter()
    {
        // Arrange
        _api.Current = OneGroup(Waiting("a", "Ari", 1));

        // Act
        IRenderedComponent<WeighInPart> cut = RenderOpen("Ari");

        // Assert
        IElement button = cut.Find(".wi-header .wi-muted").NextElementSibling!;
        button.TextContent.ShouldBe("Prenta vigtunarlista");
        button.ClassList.ShouldContain("wi-link");
        button.HasAttribute("disabled").ShouldBeFalse();
    }

    [Fact]
    public void PrintsOneSheetForEachSessionWithLifters_OnA4PortraitWithA12MmMargin_WhicheverGroupIsChosen()
    {
        // Arrange
        _api.Current = Meet(
            [Group(11, 1, Waiting("a", "Ari", 1)), Group(12, 2, Waiting("b", "Bjarni", 2)), Group(13, 3), Group(14, 4, Waiting("d", "Dagur", 4))],
            [Session(1, 11, 12), Session(2, 13), Session(3, 14)]);
        IRenderedComponent<WeighInPart> cut = RenderOpen("Ari");
        GroupButton(cut, "Holl 2").Click();

        // Act
        PressPrint(cut);

        // Assert
        Eventually.Assert(() => _print.VerifyInvoke("print").Arguments.ShouldBe(["portrait", 12]));
        cut.FindAll(".print-sheets > .ws-sheet").Select(s => string.Join('|', s.QuerySelectorAll(".ws-group").Select(g => g.TextContent)))
            .ShouldBe(["Holl 1|Holl 2", "Holl 4"]);
    }

    [Fact]
    public void ListsEachGroupInTheOrderRead_WithADashForALifterWithoutALot_AndLeavesAnEmptyGroupOut()
    {
        // Arrange
        _api.Current = Meet(
            [Group(12, 2, Waiting("c", "Cecil", 2)), Group(11, 1, Waiting("b", "Bjarni", 1), Waiting("a", "Ari", 3), Waiting("o", "Orri", null)), Group(13, 3)],
            [Session(1, 11, 12, 13)]);
        IRenderedComponent<WeighInPart> cut = Render();

        // Act
        PressPrint(cut);

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".ws-group").Select(g => g.TextContent).ShouldBe(["Holl 1", "Holl 2"]));
        SheetRows(cut).ShouldBe(["1|Bjarni|Karlar 83 kg", "3|Ari|Karlar 83 kg", "–|Orri|Karlar 83 kg", "2|Cecil|Karlar 83 kg"]);
    }

    [Theory]
    [InlineData(true, "Holl 1, pallur 1|Holl 2, pallur 2")]
    [InlineData(false, "Holl 1")]
    public void NamesThePlatform_WhenGroupsWithLiftersAreOnMoreThanOne(bool secondHasLifters, string headings)
    {
        // Arrange
        WeighInLifter[] second = secondHasLifters ? [Waiting("b", "Bjarni", 2)] : [];
        _api.Current = Meet([Group(11, 1, Waiting("a", "Ari", 1)), new WeighInGroup(12, 2, 2, second)], [Session(1, 11, 12)]);
        IRenderedComponent<WeighInPart> cut = RenderOpen("Ari");

        // Act
        PressPrint(cut);

        // Assert
        cut.WaitForAssertion(() => string.Join('|', cut.FindAll(".ws-group").Select(g => g.TextContent)).ShouldBe(headings));
    }

    [Fact]
    public void KeepsAWeighedLifterOnTheSheet_WithoutBodyWeightOrOpeners()
    {
        // Arrange
        _api.Current = Meet(
            [Group(11, 1, Weighed("hakon", "Hákon", 1, "Karlar 74 kg", 73.4m, new Opener(Discipline.Squat, 197.5m)))],
            [Session(1, 11)]);
        IRenderedComponent<WeighInPart> cut = Render();

        // Act
        PressPrint(cut);

        // Assert
        cut.WaitForAssertion(() => SheetRows(cut).ShouldBe(["1|Hákon|Karlar 74 kg"]));
        cut.Find(".ws-sheet").TextContent.ShouldNotContain("73,4");
        cut.Find(".ws-sheet").TextContent.ShouldNotContain("197,5");
    }

    [Fact]
    public void HeadsASheetWithTheMeetTheWeighInAndTheStart_WithoutTheSession_WhenOnlyOneHasLifters()
    {
        // Arrange
        _api.Current = Meet([Group(11, 1, Waiting("a", "Ari", 1)), Group(12, 2)], [Session(1, 11), Session(2, 12)]);
        IRenderedComponent<WeighInPart> cut = RenderOpen("Ari");

        // Act
        PressPrint(cut);

        // Assert
        cut.WaitForAssertion(() => HeadingLines(cut.Find(".ws-sheet")).ShouldBe(["Íslandsmót", "Vigtun 09:00–10:30", "Keppni hefst 11:00"]));
    }

    [Fact]
    public void NamesTheSessionAndItsDay_WhenMoreThanOneSessionHasLifters_AndLeavesOutTimesThatAreMissing()
    {
        // Arrange
        _api.Current = Meet(
            [Group(11, 1, Waiting("a", "Ari", 1)), Group(12, 2, Waiting("b", "Bjarni", 2))],
            [Session(1, 11), new WeighInSession(2, new DateOnly(2027, 3, 7), null, null, null, [12])]);
        IRenderedComponent<WeighInPart> cut = RenderOpen("Ari");

        // Act
        PressPrint(cut);

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".ws-sheet").Count.ShouldBe(2));
        HeadingLines(cut.FindAll(".ws-sheet")[0]).ShouldBe(["Íslandsmót", "Mótshluti 1, lau. 06.03.2027", "Vigtun 09:00–10:30", "Keppni hefst 11:00"]);
        HeadingLines(cut.FindAll(".ws-sheet")[1]).ShouldBe(["Íslandsmót", "Mótshluti 2, sun. 07.03.2027"]);
    }

    [Fact]
    public void EndsEachSheetWithTheTimeItWasPrinted()
    {
        // Arrange
        _api.Current = Meet([Group(11, 1, Waiting("a", "Ari", 1))], [Session(1, 11)], Waiting("s", "Seinn", 2));
        IRenderedComponent<WeighInPart> cut = RenderOpen("Ari");
        _time.Advance(new DateTimeOffset(2027, 3, 5, 18, 40, 0, TimeSpan.Zero) - _time.GetUtcNow());

        // Act
        PressPrint(cut);

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".ws-sheet > :last-child").Select(p => p.TextContent)
            .ShouldBe(["Prentað 05.03.2027 kl. 18:40", "Prentað 05.03.2027 kl. 18:40"]));
    }

    [Fact]
    public void PrintsLiftersWithoutAGroup_OnTheirOwnLastSheet_WithoutSessionOrTimes()
    {
        // Arrange
        _api.Current = Meet([Group(11, 1, Waiting("a", "Ari", 1))], [Session(1, 11)], Waiting("s", "Seinn", 2));
        IRenderedComponent<WeighInPart> cut = RenderOpen("Ari");

        // Act
        PressPrint(cut);

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".ws-sheet").Count.ShouldBe(2));
        IElement last = cut.FindAll(".ws-sheet")[1];
        HeadingLines(last).ShouldBe(["Íslandsmót"]);
        last.QuerySelector(".ws-group")!.TextContent.ShouldBe("Án holls");
        last.QuerySelector("td:nth-child(2)")!.TextContent.ShouldBe("Seinn");
    }

    [Fact]
    public void PrintsAMeetWithoutGroups_AsTheSheetWithoutAGroup()
    {
        // Arrange
        _api.Current = Meet([], [], Waiting("s", "Seinn", 2));
        IRenderedComponent<WeighInPart> cut = Render();

        // Act
        PressPrint(cut);

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".ws-sheet").ShouldHaveSingleItem().QuerySelector(".ws-group")!.TextContent.ShouldBe("Án holls"));
    }

    [Fact]
    public void DisablesPrinting_AndSaysWhy_WhenNoLifterHasALot()
    {
        // Arrange
        _api.Current = OneGroup(Waiting("a", "Ari", null));

        // Act
        IRenderedComponent<WeighInPart> cut = RenderOpen("Ari");

        // Assert
        PrintButton(cut).HasAttribute("disabled").ShouldBeTrue();
        PrintButton(cut).NextElementSibling!.TextContent.ShouldBe("Rásnúmer hafa ekki verið dregin.");
    }

    [Fact]
    public void DisablesPrinting_WithoutAReason_WhenTheMeetHasNoLifters()
    {
        // Arrange
        _api.Current = OneGroup();

        // Act
        IRenderedComponent<WeighInPart> cut = Render();

        // Assert
        cut.WaitForAssertion(() => PrintButton(cut).HasAttribute("disabled").ShouldBeTrue());
        cut.Find(".wi-header").TextContent.ShouldNotContain("Rásnúmer hafa ekki verið dregin.");
    }

    [Fact]
    public void AllowsPrinting_WhenOnlyALifterInAnotherListHasALot()
    {
        // Arrange
        _api.Current = Meet([Group(11, 1, Waiting("a", "Ari", null))], [Session(1, 11)], Waiting("s", "Seinn", 2));

        // Act
        IRenderedComponent<WeighInPart> cut = RenderOpen("Ari");

        // Assert
        PrintButton(cut).HasAttribute("disabled").ShouldBeFalse();
    }

    [Fact]
    public void PrintsTheLiftersAsReadWhenPressed_AndLeavesThePageAsItWas()
    {
        // Arrange
        _api.Current = Meet([Group(11, 1, Waiting("a", "Ari", 1)), Group(12, 2, Waiting("b", "Bjarni", 2))], [Session(1, 11, 12)]);
        int loaded = 0;
        IRenderedComponent<WeighInPart> cut = _context.Render<WeighInPart>(parameters => parameters
            .Add(p => p.Slug, "test-meet")
            .Add(p => p.OnLoaded, (MeetWeighIn _) => loaded++));
        Eventually.Assert(() => FocusCalls().ShouldNotBeEmpty());
        GroupButton(cut, "Holl 2").Click();
        Field(cut, "Líkamsþyngd").Change("82,5");
        int focusCalls = FocusCalls().Count;
        _api.Current = Meet([Group(11, 1, Waiting("n", "Nýr", 7))], [Session(1, 11)]);

        // Act
        PressPrint(cut);

        // Assert
        cut.WaitForAssertion(() => SheetRows(cut).ShouldBe(["7|Nýr|Karlar 83 kg"]));
        cut.Find(".wi-header h2").TextContent.ShouldBe("Vigtun, holl 2");
        OpenName(cut).ShouldBe("Bjarni");
        Field(cut, "Líkamsþyngd").GetAttribute("value").ShouldBe("82,5");
        FocusCalls().Count.ShouldBe(focusCalls);
        loaded.ShouldBe(1);
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden, "Þú hefur ekki aðgang að undirbúningi þessa móts.")]
    [InlineData(HttpStatusCode.NotFound, "Mótið fannst ekki.")]
    [InlineData(HttpStatusCode.InternalServerError, "Ekki tókst að sækja vigtunina.")]
    public void PrintsNothing_AndSaysWhyByTheList_WhenTheReadBeforePrintingFails(HttpStatusCode status, string message)
    {
        // Arrange
        _api.Current = OneGroup(Waiting("a", "Ari", 1));
        IRenderedComponent<WeighInPart> cut = RenderOpen("Ari");
        Field(cut, "Líkamsþyngd").Change("82,5");
        _api.LoadStatus = status;

        // Act
        PressPrint(cut);

        // Assert
        cut.WaitForAssertion(() => cut.Find(".wi-header + [role=alert]").TextContent.ShouldBe(message));
        _print.Invocations.ShouldBeEmpty();
        Field(cut, "Líkamsþyngd").GetAttribute("value").ShouldBe("82,5");
    }

    [Fact]
    public void RemovesTheFailedReadsMessage_AtTheNextPress()
    {
        // Arrange
        _api.Current = OneGroup(Waiting("a", "Ari", 1));
        IRenderedComponent<WeighInPart> cut = RenderOpen("Ari");
        _api.LoadStatus = HttpStatusCode.InternalServerError;
        PressPrint(cut);
        cut.WaitForAssertion(() => cut.Find("[role=alert]"));
        _api.LoadStatus = null;

        // Act
        PressPrint(cut);

        // Assert
        Eventually.Assert(() => _print.VerifyInvoke("print"));
        cut.FindAll("[role=alert]").ShouldBeEmpty();
    }

    [Fact]
    public void RemovesTheFailedReadsMessage_WhenTheListIsReadAgain()
    {
        // Arrange
        _api.Current = OneGroup(Waiting("a", "Ari", 1));
        IRenderedComponent<WeighInPart> cut = RenderOpen("Ari");
        _api.LoadStatus = HttpStatusCode.InternalServerError;
        PressPrint(cut);
        cut.WaitForAssertion(() => cut.Find("[role=alert]"));
        _api.LoadStatus = null;

        // Act
        Save(cut, "80");

        // Assert
        cut.WaitForAssertion(() => cut.FindAll("[role=alert]").ShouldBeEmpty());
    }

    [Theory]
    [InlineData(true, "Rásnúmer hafa ekki verið dregin.")]
    [InlineData(false, "")]
    public void PrintsNothing_AndDisablesTheButton_WhenTheReadBeforePrintingHasNoLotsOrNoLifters(bool hasLifters, string reason)
    {
        // Arrange
        _api.Current = OneGroup(Waiting("a", "Ari", 1));
        IRenderedComponent<WeighInPart> cut = RenderOpen("Ari");
        _api.Current = hasLifters ? OneGroup(Waiting("a", "Ari", null)) : OneGroup();

        // Act
        PressPrint(cut);

        // Assert
        cut.WaitForAssertion(() => PrintButton(cut).HasAttribute("disabled").ShouldBeTrue());
        (cut.Find(".wi-header .wi-spacer").PreviousElementSibling!.TextContent is "Rásnúmer hafa ekki verið dregin." ? "Rásnúmer hafa ekki verið dregin." : string.Empty).ShouldBe(reason);
        _print.Invocations.ShouldBeEmpty();
    }

    [Fact]
    public void AllowsPrintingAgain_WhenALaterReadOfTheListHasLots()
    {
        // Arrange
        _api.Current = OneGroup(Waiting("a", "Ari", 1));
        IRenderedComponent<WeighInPart> cut = RenderOpen("Ari");
        _api.Current = OneGroup(Waiting("a", "Ari", null));
        PressPrint(cut);
        cut.WaitForAssertion(() => PrintButton(cut).HasAttribute("disabled").ShouldBeTrue());
        _api.Current = OneGroup(Waiting("a", "Ari", 1));

        // Act
        Save(cut, "80");

        // Assert
        cut.WaitForAssertion(() => PrintButton(cut).HasAttribute("disabled").ShouldBeFalse());
    }

    [Fact]
    public void ReadsOnce_ForASecondPressWhileTheReadRuns_AndLeavesTheFormUsable()
    {
        // Arrange
        _api.Current = OneGroup(Waiting("a", "Ari", 1));
        IRenderedComponent<WeighInPart> cut = RenderOpen("Ari");
        TaskCompletionSource answer = new();
        _api.HoldLoad = answer.Task;
        PressPrint(cut);

        // Act
        PressPrint(cut);

        // Assert
        PrintButton(cut).GetAttribute("aria-disabled").ShouldBe("true");
        PrintButton(cut).HasAttribute("disabled").ShouldBeFalse();
        Field(cut, "Líkamsþyngd").HasAttribute("readonly").ShouldBeFalse();
        answer.SetResult();
        Eventually.Assert(() => _print.VerifyInvoke("print"));
        _api.Loads.ShouldBe(2);
    }

    [Fact]
    public void IgnoresAPress_WhileASaveRuns()
    {
        // Arrange
        _api.Current = OneGroup(Waiting("a", "Ari", 1), Waiting("b", "Bjarni", 2));
        IRenderedComponent<WeighInPart> cut = RenderOpen("Ari");
        TaskCompletionSource answer = new();
        _api.Hold = answer.Task;
        Save(cut, "80");

        // Act
        PressPrint(cut);

        // Assert
        PrintButton(cut).GetAttribute("aria-disabled").ShouldBe("true");
        PrintButton(cut).HasAttribute("disabled").ShouldBeFalse();
        _api.Loads.ShouldBe(1);
        answer.SetResult();
        cut.WaitForAssertion(() => OpenName(cut).ShouldBe("Bjarni"));
        _print.Invocations.ShouldBeEmpty();
    }

    public void Dispose()
    {
        _context.Dispose();
        _httpClient.Dispose();
        _api.Dispose();
    }

    [Fact]
    public async Task Removal_Succeeds_WhenTheCallToDisposeIsLost()
    {
        // Arrange
        _api.Current = OneGroup(Waiting("edda", "Edda Björk", 3, "Konur 63 kg", "63"));
        _keys.SetupVoid("dispose").SetCanceled();
        IRenderedComponent<WeighInPart> cut = RenderOpen("Edda Björk");

        // Act
        Exception? thrown = await Record.ExceptionAsync(async () => await cut.Instance.DisposeAsync());

        // Assert
        thrown.ShouldBeNull();
    }

    private static WeighInLifter Waiting(string slug, string name, int? lotNo) =>
        Waiting(slug, name, lotNo, "Karlar 83 kg", "83");

    private static WeighInLifter Waiting(string slug, string name, int? lotNo, string classLabel, string registeredClass) =>
        new(slug, name, lotNo, classLabel, registeredClass, null, null, [], [], null);

    private static WeighInLifter Weighed(string slug, string name, int lotNo, string classLabel, decimal bodyWeight, params Opener[] openers) =>
        new(slug, name, lotNo, classLabel, null, 100 + lotNo, bodyWeight, openers, [], null);

    private static WeighInLifter Locked(string slug, string name, int? platform, Discipline[] locked, params Opener[] openers) =>
        Weighed(slug, name, 1, "Karlar 83 kg", 80m, openers) with { LockedOpeners = locked, StartedPlatform = platform };

    private static List<(string Label, string Weight)> LockedTexts(IRenderedComponent<WeighInPart> cut) =>
        [.. cut.FindAll("form .wi-locked").Select(l => (l.QuerySelector("span")!.TextContent, l.QuerySelector("b")!.TextContent))];

    private static List<string?> FieldLabels(IRenderedComponent<WeighInPart> cut) =>
        [.. cut.FindAll("form input").Select(i => i.GetAttribute("aria-label"))];

    private static MeetWeighIn OneGroup(params WeighInLifter[] lifters) =>
        new("Íslandsmót", Powerlifting, [new WeighInGroup(11, 1, 1, lifters)], [], []);

    private static WeighInGroup Group(int id, int number, params WeighInLifter[] lifters) => new(id, number, 1, lifters);

    private static WeighInSession Session(int number, params int[] groupIds)
    {
        DateOnly day = new(2027, 3, 6);
        return new WeighInSession(number, day, day.ToDateTime(new TimeOnly(9, 0)), day.ToDateTime(new TimeOnly(10, 30)), day.ToDateTime(new TimeOnly(11, 0)), groupIds);
    }

    private static MeetWeighIn Meet(WeighInGroup[] groups, WeighInSession[] sessions, params WeighInLifter[] unplaced) =>
        new("Íslandsmót", Powerlifting, groups, sessions, unplaced);

    private static IElement PrintButton(IRenderedComponent<WeighInPart> cut) =>
        cut.FindAll(".wi-header button").Single(b => b.TextContent == "Prenta vigtunarlista");

    private static void PressPrint(IRenderedComponent<WeighInPart> cut)
    {
        cut.WaitForAssertion(() => PrintButton(cut));
        PrintButton(cut).Click();
    }

    private static List<string> SheetRows(IRenderedComponent<WeighInPart> cut) =>
        [.. cut.FindAll(".ws-sheet tr").Select(r => string.Join('|', r.QuerySelectorAll("td").Select(c => c.TextContent)))];

    // What stands above the first group, or above the list without one.
    private static List<string> HeadingLines(IElement sheet) =>
        [.. sheet.Children.TakeWhile(e => !e.ClassList.Contains("ws-group")).Select(e => e.TextContent)];

    private static string OpenName(IRenderedComponent<WeighInPart> cut) => cut.Find("form .wi-name").TextContent;

    private static IElement GroupButton(IRenderedComponent<WeighInPart> cut, string text) =>
        cut.FindAll(".wi-groups button").Single(b => b.TextContent == text);

    private static IElement RowButton(IRenderedComponent<WeighInPart> cut, string name) =>
        cut.FindAll("div.wi-row").Single(r => r.QuerySelector(".wi-name")!.TextContent == name).QuerySelector(":scope > button")!;

    private static void Save(IRenderedComponent<WeighInPart> cut, string bodyWeight)
    {
        Field(cut, "Líkamsþyngd").Change(bodyWeight);
        cut.Find("form.wi-form").Submit();
    }

    private static void ShouldBeAtFault(IRenderedComponent<WeighInPart> cut, string label, string message)
    {
        cut.WaitForAssertion(() => cut.Find("[role=alert]").TextContent.ShouldBe(message));
        IElement field = Field(cut, label);
        field.GetAttribute("aria-invalid").ShouldBe("true");
        field.GetAttribute("aria-describedby").ShouldBe(cut.Find("[role=alert]").Id);
        field.ParentElement!.QuerySelector("[role=alert]").ShouldNotBeNull();
        cut.FindAll("form input[aria-invalid]").ShouldHaveSingleItem();
    }

    private static void ShouldBeAboveTheButtons(IRenderedComponent<WeighInPart> cut)
    {
        cut.WaitForAssertion(() => cut.Find("[role=alert]"));
        cut.Find("[role=alert]").NextElementSibling!.QuerySelector("button[type=submit]").ShouldNotBeNull();
        cut.FindAll("form input[aria-invalid]").ShouldBeEmpty();
    }

    private static string SubmitText(IRenderedComponent<WeighInPart> cut) => cut.Find("form button[type=submit]").TextContent;

    private static AngleSharp.Dom.IElement Field(IRenderedComponent<WeighInPart> cut, string label) =>
        cut.Find($"input[aria-label='{label}']");

    private static void ShouldHaveSeen(WeighInCommand command, decimal? bodyWeight, params Opener[] openers)
    {
        WeighInSeen seen = command.Seen.ShouldNotBeNull();
        seen.BodyWeight.ShouldBe(bodyWeight);
        seen.Openers.ShouldBe(openers, ignoreOrder: true);
    }

    private static void ShouldHoldWhatWasTyped(IRenderedComponent<WeighInPart> cut)
    {
        Field(cut, "Líkamsþyngd").GetAttribute("value").ShouldBe("81,5");
        Field(cut, "Hnébeygja, opnun").GetAttribute("value").ShouldBe("125");
        Field(cut, "Bekkpressa, opnun").GetAttribute("value").ShouldBeNullOrEmpty();
        Field(cut, "Réttstöðulyfta, opnun").GetAttribute("value").ShouldBe("150");
    }

    // Ari's weigh-in with a squat opener alone, saved once and answered with the warning.
    private IRenderedComponent<WeighInPart> Warned()
    {
        _api.Warning = OpenersWarning;
        IRenderedComponent<WeighInPart> cut = RenderOpen("Ari");
        Field(cut, "Hnébeygja, opnun").Change("100");
        Save(cut, "80,5");
        cut.WaitForAssertion(() => cut.Find("[role=alert]"));
        return cut;
    }

    private IRenderedComponent<WeighInPart> RenderOpen(string name)
    {
        IRenderedComponent<WeighInPart> cut = Render();
        cut.WaitForAssertion(() => OpenName(cut).ShouldBe(name));
        Eventually.Assert(() => FocusCalls().ShouldNotBeEmpty());
        return cut;
    }

    // Opens the form of a weighed lifter in a group where everyone is weighed.
    private IRenderedComponent<WeighInPart> RenderBreyta(string name)
    {
        IRenderedComponent<WeighInPart> cut = Render();
        cut.WaitForAssertion(() => RowButton(cut, name));
        RowButton(cut, name).Click();
        Eventually.Assert(() => FocusCalls().ShouldNotBeEmpty());
        return cut;
    }

    // Ari's form is open with other text in every field when lifting starts, and is then saved and refused.
    private IRenderedComponent<WeighInPart> RefusedAsLocked(bool readFails)
    {
        WeighInLifter free = Locked("a", "Ari", platform: null, [], new Opener(Discipline.Squat, 120m), new Opener(Discipline.Bench, 60m));
        _api.Current = OneGroup(free);
        IRenderedComponent<WeighInPart> cut = RenderBreyta("Ari");
        Field(cut, "Hnébeygja, opnun").Change("125");
        Field(cut, "Réttstöðulyfta, opnun").Change("150");
        _api.Current = OneGroup(free with { LockedOpeners = [Discipline.Squat, Discipline.Bench], StartedPlatform = 1 });
        _api.SaveError = ErrorCodes.WeighInOpenersLocked;
        _api.LoadFails = readFails;

        Save(cut, "81,5");
        cut.WaitForAssertion(() => cut.Find("[role=alert]"));
        return cut;
    }

    // Ari, weighed in at 80 kg with a squat opener, is open with other text in the fields when someone else saves, and is
    // then saved and refused.
    private IRenderedComponent<WeighInPart> RefusedAsChanged(WeighInLifter savedNow, bool readFails = false)
    {
        _api.Current = OneGroup(Weighed("a", "Ari", 1, "Karlar 83 kg", 80m, new Opener(Discipline.Squat, 120m)));
        IRenderedComponent<WeighInPart> cut = RenderBreyta("Ari");
        Field(cut, "Hnébeygja, opnun").Change("125");
        Field(cut, "Réttstöðulyfta, opnun").Change("150");
        _api.Current = OneGroup(savedNow);
        _api.SaveError = ErrorCodes.WeighInChanged;
        _api.LoadFails = readFails;

        Save(cut, "81,5");
        cut.WaitForAssertion(() => cut.Find("[role=alert]"));
        return cut;
    }

    private List<(string Function, string? Target)> FocusCalls() =>
        [.. _keys.Invocations.Where(i => i.Identifier.StartsWith("focus", StringComparison.Ordinal)).Select(i => (i.Identifier, i.Arguments.Count > 0 ? (string?)i.Arguments[0] : null))];

    private IRenderedComponent<WeighInPart> Render() =>
        _context.Render<WeighInPart>(parameters => parameters.Add(p => p.Slug, "test-meet"));

    private sealed class WeighInApi : HttpMessageHandler
    {
        internal MeetWeighIn Current { get; set; } = null!;

        internal string? SaveError { get; set; }

        internal bool LoadFails { get; set; }

        // Answers a read with this status in place of the list.
        internal HttpStatusCode? LoadStatus { get; set; }

        // Holds back the answer to a read until it completes.
        internal Task HoldLoad { get; set; } = Task.CompletedTask;

        internal int Loads { get; private set; }

        internal Exception? SaveException { get; set; }

        // Holds back the answer to a save until it completes.
        internal Task Hold { get; set; } = Task.CompletedTask;

        internal List<(string Slug, WeighInCommand Command)> Saved { get; } = [];

        // Answers a save that is not confirmed with this warning about its openers.
        internal string? Warning { get; set; }

        // Every weigh-in received, saved or not.
        internal List<WeighInCommand> Sent { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string path = request.RequestUri!.AbsolutePath;

            if (request.Method == HttpMethod.Get && path == "/meets/test-meet/preparation/weigh-in")
            {
                Loads++;
                await HoldLoad;

                if (LoadFails || LoadStatus is not null)
                {
                    return new HttpResponseMessage(LoadStatus ?? HttpStatusCode.InternalServerError);
                }

                return new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(Current) };
            }

            if (request.Method == HttpMethod.Put && path.StartsWith("/meets/test-meet/preparation/weigh-in/", StringComparison.Ordinal))
            {
                await Hold;
                WeighInCommand command = (await request.Content!.ReadFromJsonAsync<WeighInCommand>(cancellationToken))!;
                Sent.Add(command);

                if (SaveException is not null)
                {
                    throw SaveException;
                }

                if (SaveError is not null)
                {
                    return new HttpResponseMessage(HttpStatusCode.Conflict) { Content = JsonContent.Create(new ErrorResponse(SaveError, SaveError)) };
                }

                if (Warning is not null && !command.Confirmed)
                {
                    return new HttpResponseMessage(HttpStatusCode.Conflict) { Content = JsonContent.Create(new ErrorResponse(ErrorCodes.WeighInOpenersQuestionable, Warning)) };
                }

                string slug = path.Split('/')[^1];
                Saved.Add((slug, command));
                Weigh(slug);
                return new HttpResponseMessage(HttpStatusCode.NoContent);
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }

        private void Weigh(string slug)
        {
            WeighInLifter Weighed(WeighInLifter lifter) =>
                lifter.AthleteSlug == slug ? lifter with { ParticipationId = 1, BodyWeight = 80m } : lifter;

            Current = Current with
            {
                Groups = [.. Current.Groups.Select(g => g with { Lifters = [.. g.Lifters.Select(Weighed)] })],
                Unplaced = [.. Current.Unplaced.Select(Weighed)],
            };
        }
    }
}
