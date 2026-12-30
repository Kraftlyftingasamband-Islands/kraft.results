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
    private static readonly Discipline[] Powerlifting = [Discipline.Squat, Discipline.Bench, Discipline.Deadlift];

    private readonly BunitContext _context = new();
    private readonly WeighInApi _api = new();
    private readonly HttpClient _httpClient;
    private readonly BunitJSModuleInterop _keys;

    public WeighInPartTests()
    {
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        _keys = _context.JSInterop.SetupModule("./Features/Platforms/WeighInPart.razor.js").SetupModule(invocation => invocation.Identifier == "attach");
        _keys.Mode = JSRuntimeMode.Loose;

        _httpClient = new HttpClient(_api) { BaseAddress = new Uri("https://api.example.com") };
        _context.Services.AddSingleton(_httpClient);
    }

    [Fact]
    public void ListsTheFirstGroupInTheOrderGiven_WithHowManyAreWeighed()
    {
        // Arrange
        _api.Current = new MeetWeighIn(
            "Íslandsmót",
            Powerlifting,
            [
                new WeighInGroup(11, 1, [Weighed("hakon", "Hákon Leifsson", 1, "Karlar 74 kg", 73.4m, new Opener(Discipline.Squat, 197.5m), new Opener(Discipline.Bench, 120m)), Waiting("edda", "Edda Björk", 3, "Konur 63 kg", "63")]),
                new WeighInGroup(12, 2, [Waiting("kjartan", "Kjartan", 5, "Karlar 83 kg", "83")]),
            ],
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
        _api.Current = new MeetWeighIn("Íslandsmót", Powerlifting, [new WeighInGroup(11, 1, [])], [Waiting("seinn", "Seinn", null, "Karlar 93 kg", "93")]);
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
        _api.Current = new MeetWeighIn("Íslandsmót", Powerlifting, [new WeighInGroup(11, 1, [Waiting("edda", "Edda Björk", 3, "Konur 63 kg", "63")])], []);
        IRenderedComponent<WeighInPart> cut = Render();
        cut.WaitForAssertion(() => cut.Find("form.wi-form"));

        // Act
        Field(cut, "Líkamsþyngd").Change("62,35");
        Field(cut, "Hnébeygja, opnun").Change("100.5");
        Field(cut, "Réttstöðulyfta, opnun").Change("120");
        cut.Find("form.wi-form").Submit();

        // Assert
        cut.WaitForAssertion(() => _api.Saved.ShouldHaveSingleItem().Slug.ShouldBe("edda"));
        WeighInCommand command = _api.Saved[0].Command;
        command.BodyWeight.ShouldBe(62.35m);
        command.Openers.ShouldBe([new Opener(Discipline.Squat, 100.5m), new Opener(Discipline.Deadlift, 120m)]);
    }

    [Fact]
    public void FillsTheFormWithWhatWasSaved_WhenChangingAWeighedLifter()
    {
        // Arrange
        WeighInLifter weighed = Weighed("hakon", "Hákon", 1, "Karlar 74 kg", 73.4m, new Opener(Discipline.Bench, 120m));
        _api.Current = new MeetWeighIn("Íslandsmót", Powerlifting, [new WeighInGroup(11, 1, [weighed])], []);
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
        _api.Current = new MeetWeighIn("Íslandsmót", [Discipline.Squat, Discipline.Bench], [new WeighInGroup(11, 1, [Waiting("a", "Ari", 1, "Karlar 83 kg", "83")])], []);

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
        _api.Current = new MeetWeighIn("Íslandsmót", Powerlifting, [new WeighInGroup(11, 1, [Waiting("edda", "Edda", 3, "Konur 63 kg", "63")])], []);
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
        _api.Current = new MeetWeighIn("Íslandsmót", Powerlifting, [new WeighInGroup(11, 1, [Waiting("edda", "Edda", 3, "Konur 63 kg", "63")])], []);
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
        cut.WaitForAssertion(() => FocusCalls().ShouldBe([("focusField", "BodyWeight")]));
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
            [new WeighInGroup(11, 1, [Waiting("a", "Ari", 1)]), new WeighInGroup(12, 2, [Waiting("c", "Cecil", 3)])],
            [Waiting("seinn", "Seinn", null)]);
        IRenderedComponent<WeighInPart> cut = RenderOpen("Ari");

        // Act
        GroupButton(cut, button).Click();

        // Assert
        OpenName(cut).ShouldBe(name);
        cut.WaitForAssertion(() => FocusCalls().Count.ShouldBe(2));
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
        cut.WaitForAssertion(() => FocusCalls().ShouldBe([("focusField", "BodyWeight"), ("focusField", "BodyWeight")]));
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
        cut.WaitForAssertion(() => FocusCalls()[^1].ShouldBe(("focusField", "BodyWeight")));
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
        _api.Current = button == "Holl 1" ? OneGroup(lifter) : new MeetWeighIn("Íslandsmót", Powerlifting, [], [lifter]);
        IRenderedComponent<WeighInPart> cut = RenderOpen("Ari");

        // Act
        Save(cut, "80");

        // Assert
        cut.WaitForAssertion(() => FocusCalls()[^1].ShouldBe(("focusGroup", null)));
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
        cut.WaitForAssertion(() => FocusCalls()[^1].ShouldBe(("focusRow", "a")));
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
        cut.WaitForAssertion(() => FocusCalls()[^1].ShouldBe(("focusRow", slug)));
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
            [new WeighInGroup(11, 1, [Waiting("a", "Ari", 1), Waiting("b", "Bjarni", 2)]), new WeighInGroup(12, 2, [])],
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
        cut.WaitForAssertion(() => _api.Saved.ShouldHaveSingleItem());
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
        _api.Current = new MeetWeighIn("Íslandsmót", Powerlifting, [new WeighInGroup(11, 1, []), new WeighInGroup(12, 2, [free])], []);
        IRenderedComponent<WeighInPart> cut = Render();
        cut.WaitForAssertion(() => GroupButton(cut, "Holl 2"));
        GroupButton(cut, "Holl 2").Click();
        RowButton(cut, "Ari").Click();
        Field(cut, "Hnébeygja, opnun").Change("125");
        _api.SaveError = ErrorCodes.WeighInOpenersLocked;
        WeighInLifter moved = free with { LockedOpeners = [Discipline.Squat], StartedPlatform = 1 };
        _api.Current = new MeetWeighIn("Íslandsmót", Powerlifting, [new WeighInGroup(11, 1, [moved]), new WeighInGroup(12, 2, [])], []);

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

    public void Dispose()
    {
        _context.Dispose();
        _httpClient.Dispose();
        _api.Dispose();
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
        new("Íslandsmót", Powerlifting, [new WeighInGroup(11, 1, lifters)], []);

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

    private static AngleSharp.Dom.IElement Field(IRenderedComponent<WeighInPart> cut, string label) =>
        cut.Find($"input[aria-label='{label}']");

    private IRenderedComponent<WeighInPart> RenderOpen(string name)
    {
        IRenderedComponent<WeighInPart> cut = Render();
        cut.WaitForAssertion(() => OpenName(cut).ShouldBe(name));
        cut.WaitForAssertion(() => FocusCalls().ShouldNotBeEmpty());
        return cut;
    }

    // Opens the form of a weighed lifter in a group where everyone is weighed.
    private IRenderedComponent<WeighInPart> RenderBreyta(string name)
    {
        IRenderedComponent<WeighInPart> cut = Render();
        cut.WaitForAssertion(() => RowButton(cut, name));
        RowButton(cut, name).Click();
        cut.WaitForAssertion(() => FocusCalls().ShouldNotBeEmpty());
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

    private List<(string Function, string? Target)> FocusCalls() =>
        [.. _keys.Invocations.Where(i => i.Identifier.StartsWith("focus", StringComparison.Ordinal)).Select(i => (i.Identifier, i.Arguments.Count > 0 ? (string?)i.Arguments[0] : null))];

    private IRenderedComponent<WeighInPart> Render() =>
        _context.Render<WeighInPart>(parameters => parameters.Add(p => p.Slug, "test-meet"));

    private sealed class WeighInApi : HttpMessageHandler
    {
        internal MeetWeighIn Current { get; set; } = null!;

        internal string? SaveError { get; set; }

        internal bool LoadFails { get; set; }

        internal Exception? SaveException { get; set; }

        // Holds back the answer to a save until it completes.
        internal Task Hold { get; set; } = Task.CompletedTask;

        internal List<(string Slug, WeighInCommand Command)> Saved { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string path = request.RequestUri!.AbsolutePath;

            if (request.Method == HttpMethod.Get && path == "/meets/test-meet/preparation/weigh-in")
            {
                if (LoadFails)
                {
                    return new HttpResponseMessage(HttpStatusCode.InternalServerError);
                }

                return new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(Current) };
            }

            if (request.Method == HttpMethod.Put && path.StartsWith("/meets/test-meet/preparation/weigh-in/", StringComparison.Ordinal))
            {
                await Hold;

                if (SaveException is not null)
                {
                    throw SaveException;
                }

                if (SaveError is not null)
                {
                    return new HttpResponseMessage(HttpStatusCode.Conflict) { Content = JsonContent.Create(new ErrorResponse(SaveError, SaveError)) };
                }

                string slug = path.Split('/')[^1];
                Saved.Add((slug, (await request.Content!.ReadFromJsonAsync<WeighInCommand>(cancellationToken))!));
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
