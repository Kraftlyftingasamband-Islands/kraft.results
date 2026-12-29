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
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Meets;

public sealed class CreateMeetPageTests : IDisposable
{
    private const string InternationalReason = "Á ekki við um alþjóðleg mót";
    private const string CalcPlacesReason = "Krefst sjálfvirkra úrslita";
    private const string ConfirmIdentifier = "confirm";

    private static readonly string[] TeamSwitchSelectors = ["#is-in-team-competition", "#show-team-points"];

    private readonly BunitContext _context = new();

    private CreateMeetCommand? _sentCommand;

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
        CreateMeetPageMockHandler handler = new(postStatus, postErrorCode, command => _sentCommand = command);
        HttpClient httpClient = new(handler) { BaseAddress = new Uri("http://localhost") };
        _context.Services.AddSingleton(httpClient);
        return _context.AddAuthorization();
    }

    private sealed class CreateMeetPageMockHandler(HttpStatusCode postStatus, string? postErrorCode, Action<CreateMeetCommand> onPost) : HttpMessageHandler
    {
        private readonly List<MeetTypeSummary> _meetTypes =
        [
            new(1, "Powerlifting", "Styrktarþraut", ["Squat", "Bench", "Deadlift"]),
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

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(_meetTypes),
            };
        }
    }
}
