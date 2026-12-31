using System.Net;
using System.Net.Http.Json;

using AngleSharp.Dom;

using Bunit;
using Bunit.TestDoubles;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Web.Client.Components;
using KRAFT.Results.Web.Client.Features.Meets;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Meets;

public sealed class CreateMeetPageTests : IDisposable
{
    private const string InternationalReason = "Á ekki við um alþjóðleg mót";
    private const string CalcPlacesReason = "Krefst sjálfvirkra úrslita";
    private const string ConfirmIdentifier = "confirm";

    private static readonly string[] TeamSwitchSelectors = ["#is-in-team-competition", "#show-team-points"];

    private static readonly EarlierMeet JuniorChampionship = new(
        "Íslandsmeistaramót unglinga í klassískum kraftlyftingum",
        new DateOnly(2026, 3, 7),
        MeetTypeId: 2,
        ResultModeId: 2,
        IsRaw: true,
        IsInternational: false,
        IsChampionship: true,
        CalcPlaces: true,
        RecordsPossible: false,
        IsInTeamCompetition: true,
        ShowTeamPoints: false);

    private static readonly EarlierMeet NordicChampionship = new(
        "Norðurlandamót í kraftlyftingum",
        new DateOnly(2025, 9, 20),
        MeetTypeId: 1,
        ResultModeId: 1,
        IsRaw: false,
        IsInternational: true,
        IsChampionship: false,
        CalcPlaces: false,
        RecordsPossible: true,
        IsInTeamCompetition: false,
        ShowTeamPoints: true);

    private readonly BunitContext _context = new();

    private readonly List<EarlierMeet> _earlierMeets =
    [
        new("Íslandsmeistaramót í bekkpressu", new DateOnly(2027, 1, 9), 2, 1, false, false, true, true, true, true, true),
        new("Íslandsmeistaramót í klassískum kraftlyftingum", new DateOnly(2026, 10, 24), 1, 1, true, false, true, true, true, true, true),
        JuniorChampionship,
        NordicChampionship,
        new("Bikarmót í kraftlyftingum", new DateOnly(2025, 11, 15), 1, 1, false, false, false, true, true, true, true),
    ];

    private HttpStatusCode _earlierMeetsStatus = HttpStatusCode.OK;
    private CreateMeetCommand? _sentCommand;
    private TaskCompletionSource? _heldMeetTypes;

    [Fact]
    public void ShowsInternationalSwitchOff()
    {
        // Arrange
        RegisterHttpClient();

        // Act
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();

        // Assert
        IElement toggle = cut.Find("#is-international");
        toggle.GetAttribute("aria-checked").ShouldBe("false");
        toggle.GetAttribute("aria-label").ShouldBe("Alþjóðlegt mót");
    }

    [Theory]
    [InlineData("Keppnin", new[] { "Án búnaðar", "Alþjóðlegt mót", "Meistaramót", "Sjálfvirk úrslit", "Met möguleg", "Telur í liðakeppni ársins" })]
    [InlineData("Birting", new[] { "Sýna stöðu félaga á mótssíðunni", "Birta í mótaskrá", "Birta úrslit" })]
    public void GroupsSwitchesInOrder(string group, string[] expectedLabels)
    {
        // Arrange
        RegisterHttpClient();

        // Act
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();

        // Assert
        IElement fieldset = cut.FindAll("fieldset").Single(f => f.QuerySelector("legend")!.TextContent.Trim() == group);
        string[] labels = [.. fieldset.QuerySelectorAll(".toggle-label").Select(l => l.TextContent.Trim())];
        labels.ShouldBe(expectedLabels);
    }

    [Theory]
    [InlineData("#is-raw", "Mótið er klassískt og úrslitin fara á klassíska lista")]
    [InlineData("#is-international", "Keppt fyrir lönd í stað félaga")]
    [InlineData("#is-championship", "Keppendur þurfa að hafa verið í félagi í 3 mánuði í stað eins")]
    [InlineData("#calc-places", "Sætin reiknast af lyftunum")]
    [InlineData("#records-possible", "Íslandsmet geta fallið á mótinu")]
    [InlineData("#is-in-team-competition", "Stigin fara í Liðakeppni 2025")]
    [InlineData("#show-team-points", "Stigatafla félaga neðst á síðunni")]
    [InlineData("#published-in-calendar", "Mótið sést á mótasíðunni")]
    [InlineData("#published-results", "Allir sjá úrslitin")]
    public void DescribesSwitchInOneLine(string switchSelector, string hint)
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();

        // Act
        cut.Find("#start-date").Change("2025-06-15");

        // Assert
        AssertHint(cut, switchSelector, hint);
    }

    [Fact]
    public void SaysPlacesAreCalculated_WhenAutomaticPlacesIsSwitchedOff()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();

        // Act
        cut.Find("#calc-places").Click();

        // Assert
        AssertHint(cut, "#calc-places", "Sætin reiknast af lyftunum");
        cut.Find("#calc-places-hint").ClassList.ShouldNotContain("is-change");
    }

    [Fact]
    public void DescribesTeamCompetitionWithoutYear_WhenNoStartDate()
    {
        // Arrange
        RegisterHttpClient();

        // Act
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();

        // Assert
        AssertHint(cut, "#is-in-team-competition", "Stigin fara í liðakeppni ársins");
    }

    [Fact]
    public void DescribesHiddenResults_WhenPublishedResultsIsOff()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();

        // Act
        cut.Find("#published-results").Click();

        // Assert
        AssertHint(cut, "#published-results", "Aðeins stjórnendur sjá úrslitin");
    }

    [Fact]
    public void ListsEffectsOfDefaultValues()
    {
        // Arrange
        RegisterHttpClient();

        // Act
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();

        // Assert
        EffectLines(cut).ShouldBe(
        [
            "Sést í mótaskránni",
            "Úrslit sjást öllum",
            "Íslandsmet geta fallið",
            "Telur ekki í liðakeppni",
            "Staða félaga sést á mótssíðunni",
        ]);
    }

    [Fact]
    public void ListsEffectsOfChangedValues()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        cut.Find("#start-date").Change("2025-06-15");

        // Act
        cut.Find("#published-in-calendar").Click();
        cut.Find("#published-results").Click();
        cut.Find("#records-possible").Click();
        cut.Find("#is-in-team-competition").Click();
        cut.Find("#show-team-points").Click();

        // Assert
        EffectLines(cut).ShouldBe(
        [
            "Sést ekki í mótaskránni",
            "Aðeins stjórnendur sjá úrslitin",
            "Engin met skráð á mótinu",
            "Telur í Liðakeppni 2025",
            "Staða félaga sést ekki",
        ]);
    }

    [Fact]
    public void ListsTeamCompetitionWithoutYear_WhenNoStartDate()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();

        // Act
        cut.Find("#is-in-team-competition").Click();

        // Assert
        EffectLines(cut).ShouldContain("Telur í liðakeppni ársins");
    }

    [Theory]
    [InlineData("#is-international")]
    [InlineData("#calc-places")]
    public void ListsNoTeamEffects_WhenTeamSwitchesAreLocked(string causeSelector)
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        cut.Find("#is-in-team-competition").Click();

        // Act
        cut.Find(causeSelector).Click();

        // Assert
        string[] lines = EffectLines(cut);
        lines.ShouldContain("Telur ekki í liðakeppni");
        lines.ShouldContain("Staða félaga sést ekki");
    }

    [Fact]
    public void PreviewsMeetHeaderFromCurrentValues()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();

        // Act
        cut.Find("#title").Input("Bikarmót 2027");
        cut.Find("#start-date").Change("2027-04-10");
        cut.Find("#location").Input("Reykjanesbær");
        cut.Find("#is-raw").Click();

        // Assert
        IElement preview = cut.Find("#meet-preview");
        preview.QuerySelector("h2")!.TextContent.ShouldBe("Bikarmót 2027");
        preview.QuerySelector(".meet-header-where")!.TextContent.ShouldBe("10.04.2027, Reykjanesbær");
        string[] tags = [.. preview.QuerySelectorAll(".meet-tag").Select(t => t.TextContent.Trim())];
        tags.ShouldBe(["Kraftlyftingar", "Klassískt"]);
    }

    [Fact]
    public void PreviewsMissingName_WhenTitleIsEmpty()
    {
        // Arrange
        RegisterHttpClient();

        // Act
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();

        // Assert
        cut.Find("#meet-preview h2").TextContent.ShouldBe("Nafn vantar");
    }

    [Fact]
    public void PreviewHasNoPageHeadingOrAdminActions_WhenAdmin()
    {
        // Arrange
        RegisterHttpClient().SetAuthorized("admin").SetRoles("Admin");

        // Act
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();

        // Assert
        IElement preview = cut.Find("#meet-preview");
        preview.QuerySelectorAll("h1").ShouldBeEmpty();
        preview.QuerySelectorAll(".admin-actions").ShouldBeEmpty();
        cut.FindAll("h1").Count.ShouldBe(1);
    }

    [Fact]
    public void OpensPreview_WhenPreviewButtonIsPressed()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        cut.Find("#meet-preview-toggle").GetAttribute("aria-expanded").ShouldBe("false");

        // Act
        cut.Find("#meet-preview-toggle").Click();

        // Assert
        IElement button = cut.Find("#meet-preview-toggle");
        button.TextContent.Trim().ShouldBe("Forskoðun");
        button.GetAttribute("aria-expanded").ShouldBe("true");
        cut.Find("#meet-preview").ClassList.ShouldContain("is-open");
    }

    [Fact]
    public void ShowsCancelThenSave_InSaveBar()
    {
        // Arrange
        RegisterHttpClient();

        // Act
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();

        // Assert
        IElement[] actions = [.. cut.Find(".save-bar").QuerySelectorAll("a, button")];
        actions.Select(a => a.TextContent.Trim()).ShouldBe(["Forskoðun", "Hætta við", "Vista og skrá annað", "Vista"]);
        actions[1].GetAttribute("href").ShouldBe("/meets");
        actions[2].GetAttribute("type").ShouldBe("button");
    }

    [Fact]
    public void ShowsNoUnsavedChanges_WhenNothingChanged()
    {
        // Arrange
        RegisterHttpClient();

        // Act
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();

        // Assert
        cut.Find(".save-bar-status").TextContent.Trim().ShouldBeEmpty();
    }

    [Fact]
    public void ShowsUnsavedChanges_WhenValueChanges()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();

        // Act
        cut.Find("#records-possible").Click();

        // Assert
        cut.Find(".save-bar-status").TextContent.Trim().ShouldBe("Óvistaðar breytingar");
    }

    [Fact]
    public void ShowsUnsavedChangesAndPreview_WhileTitleIsTyped()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();

        // Act
        cut.Find("#title").Input("B");

        // Assert
        cut.Find(".save-bar-status").TextContent.Trim().ShouldBe("Óvistaðar breytingar");
        cut.Find("#meet-preview h2").TextContent.ShouldBe("B");
    }

    [Fact]
    public void ClearsUnsavedChanges_WhenValueIsReverted()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        cut.Find("#title").Input("Bikarmót");

        // Act
        cut.Find("#title").Input(string.Empty);

        // Assert
        cut.Find(".save-bar-status").TextContent.Trim().ShouldBeEmpty();
    }

    [Fact]
    public void AsksBeforeLeavingPage_WhenThereAreUnsavedChanges()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        cut.Find("#title").Input("Bikarmót");

        // Act & Assert
        cut.FindComponent<NavigationLock>().Instance.ConfirmExternalNavigation.ShouldBeTrue();
    }

    [Fact]
    public void LeavesPageWithoutAsking_WhenNothingChanged()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        NavigationManager navigation = _context.Services.GetRequiredService<NavigationManager>();

        // Act
        navigation.NavigateTo("/meets");

        // Assert
        navigation.Uri.ShouldBe("http://localhost/meets");
        cut.FindComponent<NavigationLock>().Instance.ConfirmExternalNavigation.ShouldBeFalse();
        _context.JSInterop.VerifyNotInvoke(ConfirmIdentifier);
    }

    [Fact]
    public void ShowsUnsavedChanges_WhenNameTypedBeforeMeetTypesLoad()
    {
        // Arrange
        IRenderedComponent<CreateMeetPage> cut = RenderWithMeetTypesHeld();
        cut.Find("#title").Input("Bikarmót");

        // Act
        ReleaseMeetTypes(cut);

        // Assert
        cut.Find(".save-bar-status").TextContent.Trim().ShouldBe("Óvistaðar breytingar");
    }

    [Fact]
    public void AsksBeforeLeaving_WhenNameTypedBeforeMeetTypesLoad()
    {
        // Arrange
        IRenderedComponent<CreateMeetPage> cut = RenderWithMeetTypesHeld();
        cut.Find("#title").Input("Bikarmót");
        ReleaseMeetTypes(cut);
        NavigationManager navigation = _context.Services.GetRequiredService<NavigationManager>();

        // Act
        navigation.NavigateTo("/meets");

        // Assert
        cut.WaitForAssertion(() => _context.JSInterop.VerifyInvoke(ConfirmIdentifier));
    }

    [Fact]
    public void KeepsTypedNameAndSelectsDefaultType_WhenMeetTypesLoadAfterTyping()
    {
        // Arrange
        IRenderedComponent<CreateMeetPage> cut = RenderWithMeetTypesHeld();
        cut.Find("#title").Input("Bikarmót");

        // Act
        ReleaseMeetTypes(cut);

        // Assert
        cut.Find("#title").GetAttribute("value").ShouldBe("Bikarmót");
        cut.Find("#meet-type").GetAttribute("value").ShouldBe("1");
    }

    [Fact]
    public void LeavesWithoutUnsavedChanges_WhenUntouchedFormGetsMeetTypesLate()
    {
        // Arrange
        IRenderedComponent<CreateMeetPage> cut = RenderWithMeetTypesHeld();
        ReleaseMeetTypes(cut);
        NavigationManager navigation = _context.Services.GetRequiredService<NavigationManager>();

        // Act
        navigation.NavigateTo("/meets");

        // Assert
        cut.WaitForAssertion(() => navigation.Uri.ShouldBe("http://localhost/meets"));
        cut.Find(".save-bar-status").TextContent.Trim().ShouldBeEmpty();
        _context.JSInterop.VerifyNotInvoke(ConfirmIdentifier);
    }

    [Theory]
    [InlineData(false, "http://localhost/")]
    [InlineData(true, "http://localhost/meets")]
    public void FollowsInAppLinkOnlyWhenConfirmed_WhenThereAreUnsavedChanges(bool confirmed, string expectedAddress)
    {
        // Arrange
        RegisterHttpClient();
        _context.JSInterop.Setup<bool>(ConfirmIdentifier, _ => true).SetResult(confirmed);
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        cut.Find("#title").Input("Bikarmót");
        NavigationManager navigation = _context.Services.GetRequiredService<NavigationManager>();

        // Act
        navigation.NavigateTo("/meets");

        // Assert
        cut.WaitForAssertion(() => navigation.Uri.ShouldBe(expectedAddress));
        _context.JSInterop.VerifyInvoke(ConfirmIdentifier);
    }

    [Fact]
    public void LeavesWithoutAsking_AfterSuccessfulSave()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        FillRequiredFields(cut);
        NavigationManager navigation = _context.Services.GetRequiredService<NavigationManager>();

        // Act
        cut.Find("form").Submit();

        // Assert
        cut.WaitForAssertion(() => navigation.Uri.ShouldBe("http://localhost/meets/bikarmot-2025"));
        _context.JSInterop.VerifyNotInvoke(ConfirmIdentifier);
    }

    [Fact]
    public void ShowsSavedMessageAndEmptyForm_AfterSaveAndAnother()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        FillRequiredFields(cut);
        cut.Find("#age-group-juniors").Change(true);
        NavigationManager navigation = _context.Services.GetRequiredService<NavigationManager>();

        // Act
        cut.Find("#meet-save-and-another").Click();

        // Assert
        cut.WaitForAssertion(() => cut.Find("p[role='status']").TextContent.Trim().ShouldBe("Mót vistað: Bikarmót, 15.06.2025"));
        navigation.Uri.ShouldBe("http://localhost/");
        cut.Find("#title").GetAttribute("value").ShouldBeNullOrEmpty();
        cut.Find("#start-date").GetAttribute("value").ShouldBeNullOrEmpty();
        cut.Find("#meet-type").GetAttribute("value").ShouldBe("1");
        CheckedAgeGroups(cut).ShouldBe(["age-group-open"]);
        cut.Find(".save-bar-status").TextContent.Trim().ShouldBeEmpty();
        cut.FindAll("#meet-form-error").ShouldBeEmpty();
        _context.JSInterop.VerifyNotInvoke(ConfirmIdentifier);
    }

    [Fact]
    public void FollowsNameAndDateAgain_AfterSaveAndAnother()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        FillRequiredFields(cut);
        cut.Find("#age-group-masters").Change(true);
        cut.Find("#is-championship").Click();
        cut.Find("#registration-opens-on").Change("2025-05-01");
        cut.Find("#meet-save-and-another").Click();
        cut.WaitForAssertion(() => cut.Find("p[role='status']"));

        // Act
        cut.Find("#title").Input("Íslandsmeistaramót unglinga");
        cut.Find("#start-date").Change("2026-03-06");

        // Assert
        cut.Find("#is-championship").GetAttribute("aria-checked").ShouldBe("true");
        CheckedAgeGroups(cut).ShouldBe(["age-group-juniors"]);
        cut.Find("#registration-opens-on").GetAttribute("value").ShouldNotBeNullOrEmpty();
        cut.Find("#registration-opens-on").GetAttribute("value").ShouldNotBe("2025-05-01");
    }

    [Fact]
    public void KeepsValuesAndShowsError_WhenSaveAndAnotherFails()
    {
        // Arrange
        RegisterHttpClient(HttpStatusCode.InternalServerError);
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        FillRequiredFields(cut);

        // Act
        cut.Find("#meet-save-and-another").Click();

        // Assert
        cut.WaitForAssertion(() => cut.Find("#meet-form-error").TextContent.Trim().ShouldBe("Villa kom upp. Reyndu aftur síðar."));
        cut.Find("#title").GetAttribute("value").ShouldBe("Bikarmót");
        cut.FindAll("p[role='status']").ShouldBeEmpty();
    }

    [Fact]
    public void SendsNothing_WhenSaveAndAnotherPressedWithoutRequiredFields()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();

        // Act
        cut.Find("#meet-save-and-another").Click();

        // Assert
        cut.Find("#title-error").TextContent.ShouldContain("Nafn er skylda");
        _sentCommand.ShouldBeNull();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ShowsEndDateMessage_WhenEndDateBeforeStartDate(bool saveAndAnother)
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        FillRequiredFields(cut);
        cut.Find("#end-date").Change("2025-06-14");

        // Act
        if (saveAndAnother)
        {
            cut.Find("#meet-save-and-another").Click();
        }
        else
        {
            cut.Find("form").Submit();
        }

        // Assert
        cut.Find("#end-date-error[role='alert']").TextContent.Trim().ShouldBe("Lokadagsetning má ekki vera á undan dagsetningu.");
        cut.Find("#end-date").GetAttribute("aria-describedby").ShouldBe("end-date-error");
        cut.Find("#end-date").GetAttribute("aria-invalid").ShouldBe("true");
        _sentCommand.ShouldBeNull();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void FocusesEndDate_WhenEndDateBeforeStartDate(bool saveAndAnother)
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        FillRequiredFields(cut);
        cut.Find("#end-date").Change("2025-06-14");

        // Act
        if (saveAndAnother)
        {
            cut.Find("#meet-save-and-another").Click();
        }
        else
        {
            cut.Find("form").Submit();
        }

        // Assert
        LastFocusedElementId().ShouldBe(EndDateElementId(cut));
    }

    [Fact]
    public void FocusesTitle_AfterSaveAndAnother()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        FillRequiredFields(cut);

        // Act
        cut.Find("#meet-save-and-another").Click();

        // Assert
        cut.WaitForAssertion(() => cut.Find("p[role='status']"));
        LastFocusedElementId().ShouldBe(TitleElementId(cut));
    }

    [Theory]
    [InlineData("#end-date", "2025-06-16")]
    [InlineData("#start-date", "2025-06-10")]
    public void ClearsEndDateMessage_WhenEitherDateChanges(string selector, string value)
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        FillRequiredFields(cut);
        cut.Find("#end-date").Change("2025-06-14");
        cut.Find("form").Submit();

        // Act
        cut.Find(selector).Change(value);

        // Assert
        cut.FindAll("#end-date-error").ShouldBeEmpty();
    }

    [Fact]
    public void ShowsEndDateMessage_WhenServerRefusesEndDate()
    {
        // Arrange
        RegisterHttpClient(HttpStatusCode.BadRequest, ErrorCodes.MeetsEndDateBeforeStartDate);
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        FillRequiredFields(cut);

        // Act
        cut.Find("form").Submit();

        // Assert
        cut.WaitForAssertion(() => cut.Find("#end-date-error[role='alert']").TextContent.Trim().ShouldBe("Lokadagsetning má ekki vera á undan dagsetningu."));
        cut.FindAll("#meet-form-error").ShouldBeEmpty();
    }

    [Fact]
    public void KeepsValuesAndShowsError_WhenSaveFails()
    {
        // Arrange
        RegisterHttpClient(HttpStatusCode.InternalServerError);
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        FillRequiredFields(cut);
        NavigationManager navigation = _context.Services.GetRequiredService<NavigationManager>();

        // Act
        cut.Find("form").Submit();

        // Assert
        cut.WaitForAssertion(() => cut.Find("#meet-form-error").TextContent.Trim().ShouldBe("Villa kom upp. Reyndu aftur síðar."));
        cut.Find("#title").GetAttribute("value").ShouldBe("Bikarmót");
        cut.Find(".save-bar-status").TextContent.Trim().ShouldBe("Óvistaðar breytingar");
        navigation.Uri.ShouldBe("http://localhost/");
    }

    [Fact]
    public void SendsIsInternational_WhenSwitchedOn()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        cut.Find("#title").Input("Norðurlandamót");
        cut.Find("#start-date").Change("2025-06-15");

        // Act
        cut.Find("#is-international").Click();
        cut.Find("form").Submit();

        // Assert
        cut.WaitForAssertion(() =>
        {
            _sentCommand.ShouldNotBeNull();
            _sentCommand.IsInternational.ShouldBeTrue();
        });
    }

    [Theory]
    [InlineData("#is-in-team-competition")]
    [InlineData("#show-team-points")]
    public void LocksTeamSwitchWithInternationalReason_WhenInternationalIsOn(string switchSelector)
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();

        // Act
        cut.Find("#is-international").Click();

        // Assert
        AssertLocked(cut, switchSelector, InternationalReason);
    }

    [Theory]
    [InlineData("#is-in-team-competition")]
    [InlineData("#show-team-points")]
    public void LocksTeamSwitchWithCalcPlacesReason_WhenCalcPlacesIsOff(string switchSelector)
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();

        // Act
        cut.Find("#calc-places").Click();

        // Assert
        AssertLocked(cut, switchSelector, CalcPlacesReason);
    }

    [Theory]
    [InlineData("#is-in-team-competition")]
    [InlineData("#show-team-points")]
    public void ShowsInternationalReason_WhenBothCausesApply(string switchSelector)
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();

        // Act
        cut.Find("#calc-places").Click();
        cut.Find("#is-international").Click();

        // Assert
        AssertLocked(cut, switchSelector, InternationalReason);
    }

    [Theory]
    [InlineData("#is-international")]
    [InlineData("#calc-places")]
    public void RestoresTeamSwitches_WhenCauseIsUndone(string causeSelector)
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        cut.Find("#is-in-team-competition").Click();
        cut.Find(causeSelector).Click();

        // Act
        cut.Find(causeSelector).Click();

        // Assert
        foreach (string switchSelector in TeamSwitchSelectors)
        {
            IElement toggle = cut.Find(switchSelector);
            toggle.GetAttribute("aria-checked").ShouldBe("true");
            toggle.HasAttribute("disabled").ShouldBeFalse();
        }

        AssertHint(cut, "#is-in-team-competition", "Stigin fara í liðakeppni ársins");
        AssertHint(cut, "#show-team-points", "Stigatafla félaga neðst á síðunni");
    }

    [Theory]
    [InlineData("#is-international")]
    [InlineData("#calc-places")]
    public void SendsTeamSettingsAsFalse_WhenLocked(string causeSelector)
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        FillRequiredFields(cut);
        cut.Find("#is-in-team-competition").Click();

        // Act
        cut.Find(causeSelector).Click();
        cut.Find("form").Submit();

        // Assert
        cut.WaitForAssertion(() =>
        {
            _sentCommand.ShouldNotBeNull();
            _sentCommand.IsInTeamCompetition.ShouldBeFalse();
            _sentCommand.ShowTeamPoints.ShouldBeFalse();
        });
    }

    [Fact]
    public void SendsTeamSettings_WhenNotLocked()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        FillRequiredFields(cut);

        // Act
        cut.Find("#is-in-team-competition").Click();
        cut.Find("form").Submit();

        // Assert
        cut.WaitForAssertion(() =>
        {
            _sentCommand.ShouldNotBeNull();
            _sentCommand.IsInTeamCompetition.ShouldBeTrue();
            _sentCommand.ShowTeamPoints.ShouldBeTrue();
        });
    }

    [Fact]
    public void KeepsCalcPlaces_WhenInternationalIsSwitchedOn()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        FillRequiredFields(cut);

        // Act
        cut.Find("#is-international").Click();
        cut.Find("form").Submit();

        // Assert
        cut.Find("#calc-places").GetAttribute("aria-checked").ShouldBe("true");
        cut.WaitForAssertion(() =>
        {
            _sentCommand.ShouldNotBeNull();
            _sentCommand.CalcPlaces.ShouldBeTrue();
        });
    }

    [Fact]
    public void OffersNoBodyWeightSwitch()
    {
        // Arrange
        RegisterHttpClient();

        // Act
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();

        // Assert
        string[] labels = [.. cut.FindAll(".toggle-label").Select(l => l.TextContent.Trim())];
        labels.ShouldContain("Sýna stöðu félaga á mótssíðunni");
        labels.ShouldNotContain("Líkamsþyngd");
    }

    [Fact]
    public void OffersNoLifterTeamSwitch()
    {
        // Arrange
        RegisterHttpClient();

        // Act
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();

        // Assert
        string[] labels = [.. cut.FindAll(".toggle-label").Select(l => l.TextContent.Trim())];
        labels.ShouldContain("Sýna stöðu félaga á mótssíðunni");
        labels.ShouldNotContain("Lið keppanda");
    }

    [Fact]
    public void OffersNoIndividualPointsSwitch()
    {
        // Arrange
        RegisterHttpClient();

        // Act
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();

        // Assert
        string[] labels = [.. cut.FindAll(".toggle-label").Select(l => l.TextContent.Trim())];
        labels.ShouldContain("Sýna stöðu félaga á mótssíðunni");
        labels.ShouldNotContain("Einstaklingsstig");
    }

    [Fact]
    public void ShowsBothDeadlinesInRegistrationHint_WhenStartDateIsSet()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();

        // Act
        cut.Find("#start-date").Change("2027-02-06");

        // Assert
        cut.Find("#registration-opens-on-hint").TextContent.ShouldBe(
            "Félög geta skráð keppendur frá þessum degi til 16.01.2027 og breytt þyngdarflokkum til 23.01.2027. Autt þýðir að ekki er tekið við skráningum.");
    }

    [Fact]
    public void DescribesEmptyOpening_WhenNoStartDate()
    {
        // Arrange
        RegisterHttpClient();

        // Act
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();

        // Assert
        cut.Find("#registration-opens-on-hint").TextContent.ShouldBe("Autt þýðir að ekki er tekið við skráningum.");
    }

    [Fact]
    public void PlacesOpeningInRegistrationPanel()
    {
        // Arrange
        RegisterHttpClient();

        // Act
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();

        // Assert
        IElement fieldset = cut.FindAll("fieldset").Single(f => f.QuerySelector("legend")!.TextContent.Trim() == "Skráning");
        fieldset.QuerySelector("label[for='registration-opens-on']")!.TextContent.ShouldBe("Skráning opnar");
    }

    [Fact]
    public void SuggestsOpeningOneMonthBeforeStartDate_WhenStartDateIsChosen()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();

        // Act
        cut.Find("#start-date").Change("2027-02-06");

        // Assert
        cut.Find("#registration-opens-on").GetAttribute("value").ShouldBe("2027-01-06");
    }

    [Fact]
    public void FollowsStartDate_WhileOpeningIsUntouched()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        cut.Find("#start-date").Change("2027-02-06");

        // Act
        cut.Find("#start-date").Change("2027-03-31");

        // Assert
        cut.Find("#registration-opens-on").GetAttribute("value").ShouldBe("2027-02-28");
    }

    [Fact]
    public void KeepsAdminsOpening_WhenStartDateChanges()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        cut.Find("#start-date").Change("2027-02-06");
        cut.Find("#registration-opens-on").Change("2027-01-10");

        // Act
        cut.Find("#start-date").Change("2027-03-06");

        // Assert
        cut.Find("#registration-opens-on").GetAttribute("value").ShouldBe("2027-01-10");
    }

    [Fact]
    public void LocksAndClearsOpening_WhenInternationalIsOn()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        cut.Find("#start-date").Change("2027-02-06");

        // Act
        cut.Find("#is-international").Click();

        // Assert
        IElement input = cut.Find("#registration-opens-on");
        input.HasAttribute("disabled").ShouldBeTrue();
        input.GetAttribute("value").ShouldBeNullOrEmpty();
        cut.Find("#registration-opens-on-hint").TextContent.ShouldBe("Á ekki við um alþjóðleg mót");
    }

    [Fact]
    public void SendsNoOpening_WhenInternationalIsOn()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        FillRequiredFields(cut);
        cut.Find("#is-international").Click();

        // Act
        cut.Find("form").Submit();

        // Assert
        cut.WaitForAssertion(() =>
        {
            _sentCommand.ShouldNotBeNull();
            _sentCommand.RegistrationOpensOn.ShouldBeNull();
        });
    }

    [Fact]
    public void SuggestsOpeningAgain_WhenInternationalIsSwitchedOff()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        cut.Find("#start-date").Change("2027-02-06");
        cut.Find("#is-international").Click();

        // Act
        cut.Find("#is-international").Click();

        // Assert
        cut.Find("#registration-opens-on").GetAttribute("value").ShouldBe("2027-01-06");
    }

    [Fact]
    public void ShowsDeadlineError_WhileOpeningIsAfterDeadline()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        cut.Find("#start-date").Change("2027-02-06");

        // Act
        cut.Find("#registration-opens-on").Change("2027-01-17");

        // Assert
        cut.Find("#registration-opens-on-hint[role='alert']").TextContent.ShouldBe("Skráning þarf að opna í síðasta lagi 16.01.2027, 21 degi fyrir mót.");
        cut.Find("#registration-opens-on").GetAttribute("aria-invalid").ShouldBe("true");
    }

    [Fact]
    public void ShowsHint_WhenOpeningIsOnDeadline()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        cut.Find("#start-date").Change("2027-02-06");

        // Act
        cut.Find("#registration-opens-on").Change("2027-01-16");

        // Assert
        cut.Find("#registration-opens-on-hint").HasAttribute("role").ShouldBeFalse();
        cut.Find("#registration-opens-on").HasAttribute("aria-invalid").ShouldBeFalse();
    }

    [Fact]
    public void ShowsDeadlineUnderOpeningField_WhenServerRefusesOpening()
    {
        // Arrange
        RegisterHttpClient(HttpStatusCode.BadRequest, ErrorCodes.MeetsRegistrationOpensAfterDeadline);
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        FillRequiredFields(cut);

        // Act
        cut.Find("form").Submit();

        // Assert
        cut.WaitForAssertion(() =>
            cut.Find("#registration-opens-on-hint[role='alert']").TextContent.ShouldBe("Skráning þarf að opna í síðasta lagi 25.05.2025, 21 degi fyrir mót."));
        cut.FindAll("#meet-form-error").ShouldBeEmpty();
    }

    [Fact]
    public void SendsOpeningAndChampionship_WhenSaved()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        cut.Find("#title").Input("Íslandsmeistaramót í kraftlyftingum");
        cut.Find("#start-date").Change("2027-02-06");

        // Act
        cut.Find("form").Submit();

        // Assert
        cut.WaitForAssertion(() =>
        {
            _sentCommand.ShouldNotBeNull();
            _sentCommand.RegistrationOpensOn.ShouldBe(new DateOnly(2027, 1, 6));
            _sentCommand.IsChampionship.ShouldBeTrue();
        });
    }

    [Theory]
    [InlineData("Íslandsmeistaramót í kraftlyftingum")]
    [InlineData("íslandsmeistaramót í réttstöðulyftu")]
    [InlineData("BIKARMEISTARAMÓT")]
    [InlineData("  Bikarmót í bekkpressu")]
    public void TurnsChampionshipOn_WhenTitleStartsWithChampionshipName(string title)
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();

        // Act
        cut.Find("#title").Input(title);

        // Assert
        cut.Find("#is-championship").GetAttribute("aria-checked").ShouldBe("true");
    }

    [Theory]
    [InlineData("Ársþing")]
    [InlineData("Haustmót Íslandsmeistaramót")]
    public void LeavesChampionshipOff_WhenTitleDoesNotStartWithChampionshipName(string title)
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();

        // Act
        cut.Find("#title").Input(title);

        // Assert
        cut.Find("#is-championship").GetAttribute("aria-checked").ShouldBe("false");
    }

    [Fact]
    public void TurnsChampionshipOff_WhenTitleStopsMatching()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        cut.Find("#title").Input("Bikarmót");

        // Act
        cut.Find("#title").Input("Haustmót");

        // Assert
        cut.Find("#is-championship").GetAttribute("aria-checked").ShouldBe("false");
    }

    [Fact]
    public void KeepsAdminsChampionshipChoice_WhenTitleChanges()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        cut.Find("#title").Input("Bikarmót");
        cut.Find("#is-championship").Click();

        // Act
        cut.Find("#title").Input("Bikarmót í kraftlyftingum");

        // Assert
        cut.Find("#is-championship").GetAttribute("aria-checked").ShouldBe("false");
    }

    [Fact]
    public void OffersAgeGroupsFirstInRegistrationPanel_WithOnlyOpenChecked()
    {
        // Arrange
        RegisterHttpClient();

        // Act
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();

        // Assert
        IElement fieldset = cut.FindAll("fieldset").Single(f => f.QuerySelector("legend")!.TextContent.Trim() == "Skráning");
        IElement field = fieldset.QuerySelector(".form-field")!;
        field.QuerySelector(".form-label")!.TextContent.ShouldBe("Mótið er fyrir");
        string[] labels = [.. field.QuerySelectorAll("label").Select(l => l.TextContent.Trim())];
        labels.ShouldBe(["Unglinga", "Opinn flokk", "Öldunga"]);
        string[] checkedIds = [.. field.QuerySelectorAll("input[type='checkbox']").Where(c => c.HasAttribute("checked")).Select(c => c.Id ?? string.Empty)];
        checkedIds.ShouldBe(["age-group-open"]);
    }

    [Fact]
    public void SendsCheckedAgeGroups()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        cut.Find("#title").Input("Bikarmót");
        cut.Find("#start-date").Change("2027-06-15");

        // Act
        cut.Find("#age-group-open").Change(true);
        cut.Find("#age-group-masters").Change(true);
        cut.Find("form").Submit();

        // Assert
        cut.WaitForAssertion(() =>
        {
            _sentCommand.ShouldNotBeNull();
            _sentCommand.AgeGroups.ShouldBe(MeetAgeGroups.Open | MeetAgeGroups.Masters);
        });
    }

    [Fact]
    public void KeepsAgeGroupsEnabled_WhenInternationalIsOn()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();

        // Act
        cut.Find("#is-international").Click();

        // Assert
        string[] enabled = [.. cut.FindAll("input[type='checkbox']:not([disabled])").Select(c => c.Id ?? string.Empty)];
        enabled.ShouldBe(["age-group-juniors", "age-group-open", "age-group-masters"]);
    }

    [Fact]
    public void ShowsUnsavedChanges_WhenAgeGroupIsChecked()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();

        // Act
        cut.Find("#age-group-juniors").Change(true);

        // Assert
        cut.Find(".save-bar-status").TextContent.Trim().ShouldBe("Óvistaðar breytingar");
    }

    [Fact]
    public void PreviewsAgeGroupLabels_AsTheyAreChecked()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();

        // Act
        cut.Find("#age-group-masters").Change(true);
        cut.Find("#age-group-juniors").Change(true);
        cut.Find("#age-group-open").Change(false);

        // Assert
        string[] tags = [.. cut.Find("#meet-preview").QuerySelectorAll(".meet-tag").Select(t => t.TextContent.Trim())];
        tags.ShouldBe(["Kraftlyftingar", "Með búnaði", "Unglingar", "Öldungar"]);
    }

    [Fact]
    public void PreviewsNoAgeGroupLabel_WhenOnlyOpenIsChecked()
    {
        // Arrange
        RegisterHttpClient();

        // Act
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();

        // Assert
        string[] tags = [.. cut.Find("#meet-preview").QuerySelectorAll(".meet-tag").Select(t => t.TextContent.Trim())];
        tags.ShouldBe(["Kraftlyftingar", "Með búnaði"]);
    }

    [Theory]
    [InlineData("Íslandsmeistaramót unglinga", new[] { "age-group-juniors" })]
    [InlineData("Evrópumeistaramót unglinga, opnum flokki og öldunga", new[] { "age-group-juniors", "age-group-open", "age-group-masters" })]
    [InlineData("Íslandsmeistaramót öldunga", new[] { "age-group-masters" })]
    [InlineData("Bikarmót í kraftlyftingum", new[] { "age-group-open" })]
    public void ChecksTheGroupsTheTitleNames(string title, string[] expected)
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();

        // Act
        cut.Find("#title").Input(title);

        // Assert
        CheckedAgeGroups(cut).ShouldBe(expected);
    }

    [Fact]
    public void ChecksOnlyOpen_WhenTitleStopsNamingAGroup()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        cut.Find("#title").Input("Íslandsmeistaramót unglinga");

        // Act
        cut.Find("#title").Input("Íslandsmeistaramót");

        // Assert
        CheckedAgeGroups(cut).ShouldBe(["age-group-open"]);
    }

    [Fact]
    public void KeepsAdminsAgeGroups_WhenTitleChanges()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        cut.Find("#age-group-masters").Change(true);

        // Act
        cut.Find("#title").Input("Íslandsmeistaramót unglinga");

        // Assert
        CheckedAgeGroups(cut).ShouldBe(["age-group-open", "age-group-masters"]);
    }

    [Fact]
    public void SendsTitlesGroups_WhenSaved()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        cut.Find("#title").Input("Íslandsmeistaramót unglinga");
        cut.Find("#start-date").Change("2027-06-15");

        // Act
        cut.Find("form").Submit();

        // Assert
        cut.WaitForAssertion(() =>
        {
            _sentCommand.ShouldNotBeNull();
            _sentCommand.AgeGroups.ShouldBe(MeetAgeGroups.Juniors);
        });
    }

    [Fact]
    public void SendsNothingAndShowsError_WhenNoGroupIsChecked()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        FillRequiredFields(cut);
        cut.Find("#age-group-open").Change(false);

        // Act
        cut.Find("form").Submit();

        // Assert
        cut.WaitForAssertion(() => cut.Find("#age-groups-error[role='alert']").TextContent.Trim().ShouldBe("Veldu að minnsta kosti einn hóp."));
        cut.Find("#age-groups").GetAttribute("aria-describedby").ShouldBe("age-groups-error");
        _sentCommand.ShouldBeNull();
    }

    [Fact]
    public void ShowsAgeGroupsError_WithOtherFieldErrors()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        cut.Find("#age-group-open").Change(false);

        // Act
        cut.Find("form").Submit();

        // Assert
        cut.WaitForAssertion(() => cut.Find("#age-groups-error").TextContent.Trim().ShouldBe("Veldu að minnsta kosti einn hóp."));
        cut.Find("#title-error").TextContent.Trim().ShouldBe("Nafn er skylda");
    }

    [Fact]
    public void ClearsAgeGroupsError_WhenABoxIsChecked()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        FillRequiredFields(cut);
        cut.Find("#age-group-open").Change(false);
        cut.Find("form").Submit();
        cut.WaitForElement("#age-groups-error");

        // Act
        cut.Find("#age-group-juniors").Change(true);

        // Assert
        cut.FindAll("#age-groups-error").ShouldBeEmpty();
        cut.Find("#age-groups").HasAttribute("aria-describedby").ShouldBeFalse();
    }

    [Fact]
    public void ShowsAgeGroupsErrorUnderBoxes_WhenServerRefusesMissingGroups()
    {
        // Arrange
        RegisterHttpClient(HttpStatusCode.BadRequest, ErrorCodes.MeetsAgeGroupsRequired);
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        FillRequiredFields(cut);

        // Act
        cut.Find("form").Submit();

        // Assert
        cut.WaitForAssertion(() => cut.Find("#age-groups-error[role='alert']").TextContent.Trim().ShouldBe("Veldu að minnsta kosti einn hóp."));
        cut.FindAll("#meet-form-error").ShouldBeEmpty();
    }

    [Fact]
    public void ListsEarlierMeetsContainingTheTypedText_NewestFirstWithDates()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();

        // Act
        cut.Find("#title").Input("ÍSLANDS");

        // Assert
        cut.WaitForAssertion(() => SuggestionLines(cut).ShouldBe(
        [
            "Íslandsmeistaramót í bekkpressu 09.01.2027",
            "Íslandsmeistaramót í klassískum kraftlyftingum 24.10.2026",
            "Íslandsmeistaramót unglinga í klassískum kraftlyftingum 07.03.2026",
        ]));
        cut.Find("#title").GetAttribute("aria-expanded").ShouldBe("true");
    }

    [Fact]
    public void MatchesTextInsideTheTitle()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();

        // Act
        cut.Find("#title").Input("kraftlyftingum");

        // Assert
        cut.WaitForAssertion(() => SuggestionLines(cut).Length.ShouldBe(4));
    }

    [Fact]
    public void KeepsAccentsApart_WhenMatching()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();

        // Act
        cut.Find("#title").Input("Islands");

        // Assert
        cut.WaitForAssertion(() => cut.Find("#title").GetAttribute("aria-expanded").ShouldBe("false"));
        cut.FindAll("[role='option']").ShouldBeEmpty();
    }

    [Fact]
    public void ListsNothing_BeforeTheSecondLetter()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();

        // Act
        cut.Find("#title").Input(" Í ");

        // Assert
        cut.WaitForAssertion(() => cut.Find("#title").GetAttribute("aria-expanded").ShouldBe("false"));
        cut.FindAll("[role='option']").ShouldBeEmpty();
        cut.Find("[role='listbox']").HasAttribute("hidden").ShouldBeTrue();
    }

    [Fact]
    public void ShowsNoList_WhenNothingMatches()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();

        // Act
        cut.Find("#title").Input("Vormót");

        // Assert
        cut.WaitForAssertion(() => cut.Find("#title").GetAttribute("aria-expanded").ShouldBe("false"));
        cut.FindAll("[role='option']").ShouldBeEmpty();
        cut.Find("[role='listbox']").HasAttribute("hidden").ShouldBeTrue();
    }

    [Fact]
    public void ShowsAtMostTenMatches()
    {
        // Arrange
        _earlierMeets.Clear();
        _earlierMeets.AddRange(Enumerable.Range(1, 12).Select(i => JuniorChampionship with { Title = $"Haustmót {i}" }));
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();

        // Act
        cut.Find("#title").Input("haust");

        // Assert
        cut.WaitForAssertion(() => cut.FindAll("[role='option'] .meet-suggestion-title")
            .Select(o => o.TextContent)
            .ShouldBe(Enumerable.Range(1, 10).Select(i => $"Haustmót {i}")));
    }

    [Fact]
    public void MarksTheFieldAsACombobox()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();

        // Act
        cut.Find("#title").Input("Íslands");

        // Assert
        cut.WaitForAssertion(() => cut.FindAll("[role='option']").Count.ShouldBe(3));
        IElement input = cut.Find("#title");
        IElement listbox = cut.Find("[role='listbox']");
        input.ShouldSatisfyAllConditions(
            () => input.GetAttribute("role").ShouldBe("combobox"),
            () => input.GetAttribute("autocomplete").ShouldBe("off"),
            () => input.GetAttribute("aria-autocomplete").ShouldBe("list"),
            () => input.GetAttribute("aria-controls").ShouldBe(listbox.Id),
            () => input.HasAttribute("aria-activedescendant").ShouldBeFalse(),
            () => listbox.GetAttribute("aria-label").ShouldBe("Fyrri mót"),
            () => cut.FindAll("[role='option']").ShouldAllBe(o => o.GetAttribute("aria-selected") == "false"));
        _context.JSInterop.VerifyInvoke("Kraftresults.setupComboboxInput").Arguments[0].ShouldBe("title");
    }

    [Fact]
    public void MovesTheHighlight_WithTheArrowKeys()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        cut.Find("#title").Input("Íslands");

        // Act
        cut.Find("#title").KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });
        cut.Find("#title").KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });
        cut.Find("#title").KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });
        cut.Find("#title").KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });
        cut.Find("#title").KeyDown(new KeyboardEventArgs { Key = "ArrowUp" });

        // Assert
        IElement highlighted = cut.Find("[role='option'][aria-selected='true']");
        highlighted.QuerySelector(".meet-suggestion-title")!.TextContent.ShouldBe("Íslandsmeistaramót í klassískum kraftlyftingum");
        cut.Find("#title").GetAttribute("aria-activedescendant").ShouldBe(highlighted.Id);
    }

    [Fact]
    public void PicksTheHighlightedRowWithoutSaving_WhenEnterIsPressed()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        cut.Find("#title").Input("unglinga");
        cut.Find("#title").KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });

        // Act
        cut.Find("#title").KeyDown(new KeyboardEventArgs { Key = "Enter" });

        // Assert
        cut.Find("#title").GetAttribute("value").ShouldBe(JuniorChampionship.Title);
        cut.Find("#title").GetAttribute("aria-expanded").ShouldBe("false");
        cut.FindAll("[role='option']").ShouldBeEmpty();
        _sentCommand.ShouldBeNull();
    }

    [Fact]
    public void PicksARow_WhenClicked()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        cut.Find("#title").Input("Íslands");

        // Act
        cut.FindAll("[role='option']")[2].Click();

        // Assert
        cut.Find("#title").GetAttribute("value").ShouldBe(JuniorChampionship.Title);
        cut.Find("#title").GetAttribute("aria-expanded").ShouldBe("false");
        cut.Find("#is-raw").GetAttribute("aria-checked").ShouldBe("true");
    }

    [Fact]
    public void OnlyClosesTheList_WhenEnterIsPressedWithNoHighlight()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        cut.Find("#title").Input("Íslands");

        // Act
        cut.Find("#title").KeyDown(new KeyboardEventArgs { Key = "Enter" });

        // Assert
        cut.Find("#title").GetAttribute("aria-expanded").ShouldBe("false");
        cut.Find("#title").GetAttribute("value").ShouldBe("Íslands");
        cut.Find("#is-raw").GetAttribute("aria-checked").ShouldBe("false");
        _sentCommand.ShouldBeNull();
    }

    [Fact]
    public void ClosesTheListAndKeepsTheText_WhenEscapeIsPressed()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        cut.Find("#title").Input("Íslands");
        cut.Find("#title").KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });

        // Act
        cut.Find("#title").KeyDown(new KeyboardEventArgs { Key = "Escape" });

        // Assert
        cut.Find("#title").GetAttribute("aria-expanded").ShouldBe("false");
        cut.Find("#title").GetAttribute("value").ShouldBe("Íslands");
        cut.Find("#is-raw").GetAttribute("aria-checked").ShouldBe("false");
    }

    [Fact]
    public void ClosesTheListWithoutPicking_WhenFocusLeavesTheField()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        cut.Find("#title").Input("Íslands");
        cut.Find("#title").KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });

        // Act
        cut.Find("#title").KeyDown(new KeyboardEventArgs { Key = "Tab" });
        cut.Find("#title").Blur();

        // Assert
        cut.Find("#title").GetAttribute("aria-expanded").ShouldBe("false");
        cut.Find("#title").GetAttribute("value").ShouldBe("Íslands");
        cut.Find("#is-raw").GetAttribute("aria-checked").ShouldBe("false");
    }

    [Fact]
    public void LeavesTheFormAsToday_WhenTypingOnWithoutPicking()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        cut.Find("#title").Input("Íslandsmeistaramót unglinga");
        cut.Find("#start-date").Change("2027-02-06");

        // Act
        cut.Find("form").Submit();

        // Assert
        cut.WaitForAssertion(() => _sentCommand.ShouldNotBeNull());
        _sentCommand.ShouldSatisfyAllConditions(
            () => _sentCommand!.Title.ShouldBe("Íslandsmeistaramót unglinga"),
            () => _sentCommand!.MeetTypeId.ShouldBe(1),
            () => _sentCommand!.ResultModeId.ShouldBe(1),
            () => _sentCommand!.IsRaw.ShouldBeFalse(),
            () => _sentCommand!.RecordsPossible.ShouldBeTrue(),
            () => _sentCommand!.IsChampionship.ShouldBeTrue(),
            () => _sentCommand!.AgeGroups.ShouldBe(MeetAgeGroups.Juniors));
    }

    [Fact]
    public void WorksWithoutSuggestionsOrError_WhenEarlierMeetsFailToLoad()
    {
        // Arrange
        _earlierMeetsStatus = HttpStatusCode.InternalServerError;
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();

        // Act
        cut.Find("#title").Input("Íslands");

        // Assert
        cut.FindAll("[role='listbox']").ShouldBeEmpty();
        cut.Find("#title").HasAttribute("role").ShouldBeFalse();
        cut.Find("#title").HasAttribute("aria-expanded").ShouldBeFalse();
        cut.FindAll("#meet-form-error").ShouldBeEmpty();
        cut.Find("#start-date").Change("2025-06-15");
        cut.Find("form").Submit();
        cut.WaitForAssertion(() => _sentCommand.ShouldNotBeNull().Title.ShouldBe("Íslands"));
    }

    [Fact]
    public void CopiesNameTypeResultModeAndSwitches_WhenAMeetIsPicked()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        PickEarlierMeet(cut, "unglinga");
        cut.Find("#start-date").Change("2027-03-06");

        // Act
        cut.Find("form").Submit();

        // Assert
        cut.WaitForAssertion(() => _sentCommand.ShouldNotBeNull());
        _sentCommand.ShouldSatisfyAllConditions(
            () => _sentCommand!.Title.ShouldBe(JuniorChampionship.Title),
            () => _sentCommand!.MeetTypeId.ShouldBe(2),
            () => _sentCommand!.ResultModeId.ShouldBe(2),
            () => _sentCommand!.IsRaw.ShouldBeTrue(),
            () => _sentCommand!.IsInternational.ShouldBeFalse(),
            () => _sentCommand!.IsChampionship.ShouldBeTrue(),
            () => _sentCommand!.CalcPlaces.ShouldBeTrue(),
            () => _sentCommand!.RecordsPossible.ShouldBeFalse(),
            () => _sentCommand!.IsInTeamCompetition.ShouldBeTrue(),
            () => _sentCommand!.ShowTeamPoints.ShouldBeFalse());
    }

    [Fact]
    public void ShowsTheCopiedValuesInTheForm_WhenAMeetIsPicked()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();

        // Act
        PickEarlierMeet(cut, "unglinga");

        // Assert
        cut.ShouldSatisfyAllConditions(
            () => cut.Find("#title").GetAttribute("value").ShouldBe(JuniorChampionship.Title),
            () => cut.Find("#meet-type").GetAttribute("value").ShouldBe("2"),
            () => cut.Find("#result-mode").GetAttribute("value").ShouldBe("2"),
            () => cut.Find("#is-raw").GetAttribute("aria-checked").ShouldBe("true"),
            () => cut.Find("#is-international").GetAttribute("aria-checked").ShouldBe("false"),
            () => cut.Find("#is-championship").GetAttribute("aria-checked").ShouldBe("true"),
            () => cut.Find("#calc-places").GetAttribute("aria-checked").ShouldBe("true"),
            () => cut.Find("#records-possible").GetAttribute("aria-checked").ShouldBe("false"),
            () => cut.Find("#is-in-team-competition").GetAttribute("aria-checked").ShouldBe("true"),
            () => cut.Find("#show-team-points").GetAttribute("aria-checked").ShouldBe("false"));
    }

    [Fact]
    public void LeavesThePublishingSwitchesAsTheyAre_WhenAMeetIsPicked()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        cut.Find("#published-results").Click();

        // Act
        PickEarlierMeet(cut, "unglinga");

        // Assert
        cut.Find("#published-results").GetAttribute("aria-checked").ShouldBe("false");
        cut.Find("#published-in-calendar").GetAttribute("aria-checked").ShouldBe("true");
    }

    [Fact]
    public void LeavesDatesLocationAndTextAndFocusesTheDate_WhenAMeetIsPicked()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        cut.Find("#location").Input("Akureyri");
        cut.Find("#text").Input("Mæting kl. 9");

        // Act
        PickEarlierMeet(cut, "unglinga");

        // Assert
        cut.Find("#start-date").GetAttribute("value").ShouldBeNullOrEmpty();
        cut.Find("#end-date").GetAttribute("value").ShouldBeNullOrEmpty();
        cut.Find("#location").GetAttribute("value").ShouldBe("Akureyri");
        cut.Find("#text").GetAttribute("value").ShouldBe("Mæting kl. 9");
        cut.WaitForAssertion(() => LastFocusedElementId().ShouldBe(StartDateElementId(cut)));
    }

    [Fact]
    public void SuggestsTheAgeGroupsFromTheName_WhenAMeetIsPicked()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();

        // Act
        PickEarlierMeet(cut, "unglinga");

        // Assert
        CheckedAgeGroups(cut).ShouldBe(["age-group-juniors"]);
    }

    [Fact]
    public void KeepsAdminsAgeGroups_WhenAMeetIsPicked()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        cut.Find("#age-group-masters").Change(true);

        // Act
        PickEarlierMeet(cut, "unglinga");

        // Assert
        CheckedAgeGroups(cut).ShouldBe(["age-group-open", "age-group-masters"]);
    }

    [Fact]
    public void SuggestsTheOpening_WhenADomesticMeetIsPickedAfterTheDate()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        cut.Find("#is-international").Click();
        cut.Find("#start-date").Change("2027-03-06");

        // Act
        PickEarlierMeet(cut, "unglinga");

        // Assert
        cut.Find("#registration-opens-on").GetAttribute("value").ShouldBe("2027-02-06");
        cut.Find("#registration-opens-on").HasAttribute("disabled").ShouldBeFalse();
    }

    [Fact]
    public void EmptiesAndLocksTheOpeningAndTeamSwitches_WhenAnInternationalMeetIsPicked()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        cut.Find("#start-date").Change("2027-03-06");

        // Act
        PickEarlierMeet(cut, "Norðurlanda");

        // Assert
        cut.Find("#is-international").GetAttribute("aria-checked").ShouldBe("true");
        cut.Find("#registration-opens-on").GetAttribute("value").ShouldBeNullOrEmpty();
        cut.Find("#registration-opens-on").HasAttribute("disabled").ShouldBeTrue();
        AssertLocked(cut, "#is-in-team-competition", InternationalReason);
        AssertLocked(cut, "#show-team-points", InternationalReason);
    }

    [Fact]
    public void KeepsTheCopiedChampionshipButFollowsTheNameWithAgeGroups_WhenTheNameChangesAfterPicking()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        PickEarlierMeet(cut, "unglinga");

        // Act
        cut.Find("#title").Input("Vormót öldunga");

        // Assert
        cut.Find("#is-championship").GetAttribute("aria-checked").ShouldBe("true");
        CheckedAgeGroups(cut).ShouldBe(["age-group-masters"]);
    }

    [Fact]
    public void ReplacesEveryCopiedValue_WhenAnotherMeetIsPicked()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        PickEarlierMeet(cut, "unglinga");
        cut.Find("#start-date").Change("2027-03-06");

        // Act
        PickEarlierMeet(cut, "Norðurlanda");
        cut.Find("form").Submit();

        // Assert
        cut.WaitForAssertion(() => _sentCommand.ShouldNotBeNull());
        _sentCommand.ShouldSatisfyAllConditions(
            () => _sentCommand!.Title.ShouldBe(NordicChampionship.Title),
            () => _sentCommand!.MeetTypeId.ShouldBe(1),
            () => _sentCommand!.ResultModeId.ShouldBe(1),
            () => _sentCommand!.IsRaw.ShouldBeFalse(),
            () => _sentCommand!.IsInternational.ShouldBeTrue(),
            () => _sentCommand!.IsChampionship.ShouldBeFalse(),
            () => _sentCommand!.CalcPlaces.ShouldBeFalse(),
            () => _sentCommand!.RecordsPossible.ShouldBeTrue(),
            () => _sentCommand!.RegistrationOpensOn.ShouldBeNull(),
            () => _sentCommand!.AgeGroups.ShouldBe(MeetAgeGroups.Open));
    }

    [Fact]
    public void SuggestsTheMeetJustSaved_AfterSaveAndAnother()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        cut.Find("#title").Input("Vormót Gróttu");
        cut.Find("#start-date").Change("2027-04-10");
        cut.Find("#meet-save-and-another").Click();
        cut.WaitForAssertion(() => cut.Find("p[role='status']"));

        // Act
        cut.Find("#title").Input("vormót");

        // Assert
        cut.WaitForAssertion(() => SuggestionLines(cut).ShouldBe(["Vormót Gróttu 10.04.2027"]));
    }

    [Fact]
    public void SetsUpTheKeysOfTheNewNameField_AfterSaveAndAnother()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        FillRequiredFields(cut);

        // Act
        cut.Find("#meet-save-and-another").Click();

        // Assert
        cut.WaitForAssertion(() => cut.Find("p[role='status']"));
        cut.WaitForAssertion(() => _context.JSInterop.VerifyInvoke("Kraftresults.setupComboboxInput", calledTimes: 2));
    }

    [Fact]
    public void ClosesTheList_AfterSaveAndAnother()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        cut.Find("#title").Input("Íslands");
        cut.Find("#start-date").Change("2027-04-10");

        // Act
        cut.Find("#meet-save-and-another").Click();

        // Assert
        cut.WaitForAssertion(() => cut.Find("p[role='status']"));
        cut.Find("#title").GetAttribute("aria-expanded").ShouldBe("false");
        cut.FindAll("[role='option']").ShouldBeEmpty();
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    private static void AssertLocked(IRenderedComponent<CreateMeetPage> cut, string switchSelector, string reason)
    {
        IElement toggle = cut.Find(switchSelector);
        toggle.GetAttribute("aria-checked").ShouldBe("false");
        toggle.HasAttribute("disabled").ShouldBeTrue();
        string? hintId = toggle.GetAttribute("aria-describedby");
        hintId.ShouldNotBeNull();
        cut.Find($"#{hintId}").TextContent.ShouldBe(reason);
    }

    private static void AssertHint(IRenderedComponent<CreateMeetPage> cut, string switchSelector, string hint)
    {
        string? hintId = cut.Find(switchSelector).GetAttribute("aria-describedby");
        hintId.ShouldNotBeNull();
        cut.Find($"#{hintId}").TextContent.ShouldBe(hint);
    }

    private static string[] CheckedAgeGroups(IRenderedComponent<CreateMeetPage> cut) =>
        [.. cut.FindAll("#age-groups input[type='checkbox']").Where(c => c.HasAttribute("checked")).Select(c => c.Id ?? string.Empty)];

    private static string[] SuggestionLines(IRenderedComponent<CreateMeetPage> cut) =>
        [.. cut.FindAll("[role='option']").Select(o => string.Join(' ', o.Children.Select(c => c.TextContent.Trim())))];

    private static void PickEarlierMeet(IRenderedComponent<CreateMeetPage> cut, string typed)
    {
        cut.Find("#title").Input(typed);
        cut.Find("#title").KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });
        cut.Find("#title").KeyDown(new KeyboardEventArgs { Key = "Enter" });
    }

    private static string StartDateElementId(IRenderedComponent<CreateMeetPage> cut) =>
        cut.FindComponents<InputDate<DateOnly?>>()
            .Single(c => Equals(c.Instance.AdditionalAttributes?["id"], "start-date"))
            .Instance.Element.ShouldNotBeNull().Id;

    private static string[] EffectLines(IRenderedComponent<CreateMeetPage> cut) =>
        [.. cut.FindAll("#meet-preview .effects-list li").Select(l => l.TextContent.Trim())];

    private static string TitleElementId(IRenderedComponent<CreateMeetPage> cut) =>
        cut.FindComponent<LiveInputText>().Instance.Element.ShouldNotBeNull().Id;

    private static string EndDateElementId(IRenderedComponent<CreateMeetPage> cut) =>
        cut.FindComponents<InputDate<DateOnly?>>()
            .Single(c => Equals(c.Instance.AdditionalAttributes?["id"], "end-date"))
            .Instance.Element.ShouldNotBeNull().Id;

    private static void FillRequiredFields(IRenderedComponent<CreateMeetPage> cut)
    {
        cut.Find("#title").Input("Bikarmót");
        cut.Find("#start-date").Change("2025-06-15");
    }

    private IRenderedComponent<CreateMeetPage> RenderWithMeetTypesHeld()
    {
        _heldMeetTypes = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        RegisterHttpClient();
        return _context.Render<CreateMeetPage>();
    }

    private void ReleaseMeetTypes(IRenderedComponent<CreateMeetPage> cut)
    {
        _heldMeetTypes.ShouldNotBeNull().SetResult();
        cut.WaitForAssertion(() => cut.Find("#meet-type").GetAttribute("value").ShouldBe("1"));
    }

    private string LastFocusedElementId()
    {
        IReadOnlyList<JSRuntimeInvocation> focusCalls = _context.JSInterop.Invocations
            .Where(i => i.Identifier == "Blazor._internal.domWrapper.focus")
            .ToList();
        focusCalls.ShouldNotBeEmpty();
        return focusCalls[^1].Arguments[0].ShouldBeOfType<ElementReference>().Id;
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private BunitAuthorizationContext RegisterHttpClient(HttpStatusCode postStatus = HttpStatusCode.Created, string? postErrorCode = null)
    {
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        CreateMeetPageMockHandler handler = new(
            postStatus,
            postErrorCode,
            OnPost,
            () => _earlierMeetsStatus,
            () => _earlierMeets,
            () => _heldMeetTypes?.Task ?? Task.CompletedTask);
        HttpClient httpClient = new(handler) { BaseAddress = new Uri("http://localhost") };
        _context.Services.AddSingleton(httpClient);
        return _context.AddAuthorization();
    }

    private void OnPost(CreateMeetCommand command)
    {
        _sentCommand = command;
        _earlierMeets.Insert(0, new EarlierMeet(
            command.Title,
            command.StartDate,
            command.MeetTypeId ?? 1,
            command.ResultModeId,
            command.IsRaw,
            command.IsInternational,
            command.IsChampionship,
            command.CalcPlaces,
            command.RecordsPossible,
            command.IsInTeamCompetition,
            command.ShowTeamPoints));
    }

    private sealed class CreateMeetPageMockHandler(
        HttpStatusCode postStatus,
        string? postErrorCode,
        Action<CreateMeetCommand> onPost,
        Func<HttpStatusCode> earlierMeetsStatus,
        Func<IReadOnlyList<EarlierMeet>> earlierMeets,
        Func<Task> meetTypesAnswer) : HttpMessageHandler
    {
        private readonly List<MeetTypeSummary> _meetTypes =
        [
            new(1, "Powerlifting", "Styrktarþraut", ["Squat", "Bench", "Deadlift"]),
            new(2, "Benchpress", "Bekkpressa", ["Bench"]),
        ];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Method == HttpMethod.Post)
            {
                onPost((await request.Content!.ReadFromJsonAsync<CreateMeetCommand>(cancellationToken))!);
                return postErrorCode is null
                    ? new HttpResponseMessage(postStatus) { Content = JsonContent.Create(new { Slug = "bikarmot-2025" }) }
                    : new HttpResponseMessage(postStatus) { Content = JsonContent.Create(new ErrorResponse(postErrorCode, "Refused.")) };
            }

            if (request.RequestUri!.AbsolutePath == "/meets/earlier")
            {
                return earlierMeetsStatus() == HttpStatusCode.OK
                    ? new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(earlierMeets().ToList()) }
                    : new HttpResponseMessage(earlierMeetsStatus());
            }

            if (request.RequestUri.AbsolutePath == "/meets/types")
            {
                await meetTypesAnswer().WaitAsync(cancellationToken);
            }

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(_meetTypes),
            };
        }
    }
}
