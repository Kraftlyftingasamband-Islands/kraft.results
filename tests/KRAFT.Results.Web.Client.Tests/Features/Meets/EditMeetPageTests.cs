using System.Net;
using System.Net.Http.Json;

using Bunit;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Web.Client.Features.Meets;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Meets;

public sealed class EditMeetPageTests : IDisposable
{
    private static readonly string[] TeamSwitchSelectors = ["#is-in-team-competition", "#show-team-points"];

    private readonly BunitContext _context = new();
    private UpdateMeetCommand? _sentCommand;

    [Fact]
    public void ShowsLoadingSpinner_WhenDataIsBeingFetched()
    {
        // Arrange
        RegisterHttpClient(delay: true);

        // Act
        IRenderedComponent<EditMeetPage> cut = _context.Render<EditMeetPage>(
            p => p.Add(c => c.Slug, "test-meet"));

        // Assert
        cut.Find("[role='status']").ShouldNotBeNull();
        cut.Find(".visually-hidden").TextContent.ShouldBe("Sæki gögn...");
    }

    [Fact]
    public void ShowsTheMeetBarWithBreytaCurrent_AboveTheTitle_AndKeepsHaettaVid()
    {
        // Arrange
        RegisterHttpClient();
        _context.AddAuthorization().SetAuthorized("admin").SetRoles("Admin");

        // Act
        IRenderedComponent<EditMeetPage> cut = _context.Render<EditMeetPage>(p => p.Add(c => c.Slug, "test-meet"));

        // Assert
        cut.WaitForAssertion(() => cut.FindAll("nav.meet-bar a").Select(a => a.TextContent).ShouldBe(["Mótssíða", "Skrá úrslit", "Breyta"]));
        cut.Find("nav.meet-bar a[aria-current='page']").TextContent.ShouldBe("Breyta");
        cut.Find("nav.meet-bar").NextElementSibling!.TextContent.ShouldBe("Breyta móti");
        cut.WaitForAssertion(() => cut.FindAll("a").ShouldContain(a => a.TextContent.Contains("Hætta við", StringComparison.Ordinal)));
    }

    [Fact]
    public void ShowsTheMeetBarWithOnlyTheMeetPage_WhenTheMeetCannotBeLoaded()
    {
        // Arrange
        RegisterFailingHttpClient();

        // Act
        IRenderedComponent<EditMeetPage> cut = _context.Render<EditMeetPage>(p => p.Add(c => c.Slug, "test-meet"));

        // Assert
        cut.WaitForAssertion(() => cut.Find("[role='alert']"));
        cut.FindAll("nav.meet-bar a").Select(a => (a.TextContent, a.GetAttribute("href"))).ShouldBe([("Mótssíða", "/meets/test-meet")]);
    }

    [Fact]
    public void ShowsNotFoundMessage_WhenTheApiAnswers404()
    {
        // Arrange
        RegisterNotFoundHttpClient();

        // Act
        IRenderedComponent<EditMeetPage> cut = _context.Render<EditMeetPage>(p => p.Add(c => c.Slug, "nonexistent"));

        // Assert
        cut.WaitForAssertion(() => cut.Find("[role='alert']").TextContent.Trim().ShouldBe("Mót fannst ekki."));
    }

    [Fact]
    public void ShowsNotFoundMessage_WhenMeetReturnsNull()
    {
        // Arrange
        RegisterNullMeetHttpClient();

        // Act
        IRenderedComponent<EditMeetPage> cut = _context.Render<EditMeetPage>(
            p => p.Add(c => c.Slug, "nonexistent"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("[role='alert']").ShouldNotBeNull();
            cut.Find("[role='alert']").TextContent.ShouldContain("fannst ekki");
        });
    }

    [Fact]
    public void ShowsErrorWithRetryButton_WhenHttpRequestFails()
    {
        // Arrange
        RegisterFailingHttpClient();

        // Act
        IRenderedComponent<EditMeetPage> cut = _context.Render<EditMeetPage>(
            p => p.Add(c => c.Slug, "test-meet"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("[role='alert']").ShouldNotBeNull();
            cut.Find(".retry-btn").ShouldNotBeNull();
        });
    }

    [Fact]
    public void ShowsMeetForm_WhenLoaded()
    {
        // Arrange
        RegisterHttpClient();

        // Act
        IRenderedComponent<EditMeetPage> cut = _context.Render<EditMeetPage>(
            p => p.Add(c => c.Slug, "test-meet"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("form").ShouldNotBeNull();
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ShowsStoredIsInternational_WhenLoaded(bool isInternational)
    {
        // Arrange
        RegisterHttpClient(isInternational: isInternational);

        // Act
        IRenderedComponent<EditMeetPage> cut = _context.Render<EditMeetPage>(
            p => p.Add(c => c.Slug, "test-meet"));

        // Assert
        cut.WaitForAssertion(() =>
            cut.Find("#is-international").GetAttribute("aria-checked").ShouldBe(isInternational ? "true" : "false"));
    }

    [Fact]
    public void KeepsStoredIsInternational_WhenSaved()
    {
        // Arrange
        RegisterHttpClient(isInternational: true);
        IRenderedComponent<EditMeetPage> cut = _context.Render<EditMeetPage>(
            p => p.Add(c => c.Slug, "test-meet"));
        cut.WaitForElement("form");

        // Act
        cut.Find("form").Submit();

        // Assert
        Eventually.Assert(() =>
        {
            _sentCommand.ShouldNotBeNull();
            _sentCommand.IsInternational.ShouldBeTrue();
        });
    }

    [Fact]
    public void LocksTeamSwitches_WhenStoredMeetIsInternational()
    {
        // Arrange
        RegisterHttpClient(isInternational: true);

        // Act
        IRenderedComponent<EditMeetPage> cut = _context.Render<EditMeetPage>(
            p => p.Add(c => c.Slug, "test-meet"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            foreach (string switchSelector in TeamSwitchSelectors)
            {
                AngleSharp.Dom.IElement toggle = cut.Find(switchSelector);
                toggle.HasAttribute("disabled").ShouldBeTrue();
                cut.Find($"#{toggle.GetAttribute("aria-describedby")}").TextContent.ShouldBe("Á ekki við um alþjóðleg mót");
            }
        });
    }

    [Fact]
    public void KeepsStoredTeamSettingsOff_WhenCauseIsUndone()
    {
        // Arrange
        RegisterHttpClient(isInternational: true);
        IRenderedComponent<EditMeetPage> cut = _context.Render<EditMeetPage>(
            p => p.Add(c => c.Slug, "test-meet"));
        cut.WaitForElement("form");

        // Act
        cut.Find("#is-international").Click();

        // Assert
        foreach (string switchSelector in TeamSwitchSelectors)
        {
            AngleSharp.Dom.IElement toggle = cut.Find(switchSelector);
            toggle.GetAttribute("aria-checked").ShouldBe("false");
            toggle.HasAttribute("disabled").ShouldBeFalse();
        }
    }

    [Fact]
    public void RestoresStoredTeamSettings_WhenInternationalIsSwitchedOnAndOff()
    {
        // Arrange
        RegisterHttpClient(teamSettingsOn: true);
        IRenderedComponent<EditMeetPage> cut = _context.Render<EditMeetPage>(
            p => p.Add(c => c.Slug, "test-meet"));
        cut.WaitForElement("form");
        cut.Find("#is-international").Click();

        // Act
        cut.Find("#is-international").Click();

        // Assert
        cut.Find("#is-in-team-competition").GetAttribute("aria-checked").ShouldBe("true");
        cut.Find("#show-team-points").GetAttribute("aria-checked").ShouldBe("true");
    }

    [Fact]
    public void ShowsCancelToMeetPageThenSave_WhenLoaded()
    {
        // Arrange
        RegisterHttpClient();

        // Act
        IRenderedComponent<EditMeetPage> cut = _context.Render<EditMeetPage>(
            p => p.Add(c => c.Slug, "test-meet"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            AngleSharp.Dom.IElement[] actions = [.. cut.Find(".save-bar").QuerySelectorAll("a, button[type='submit']")];
            actions.Select(a => a.TextContent.Trim()).ShouldBe(["Hætta við", "Vista"]);
            actions[0].GetAttribute("href").ShouldBe("/meets/test-meet");
        });
    }

    [Fact]
    public void ShowsNoUnsavedChanges_WhenLoaded()
    {
        // Arrange
        RegisterHttpClient(teamSettingsOn: true);

        // Act
        IRenderedComponent<EditMeetPage> cut = _context.Render<EditMeetPage>(
            p => p.Add(c => c.Slug, "test-meet"));

        // Assert
        cut.WaitForAssertion(() => cut.Find(".save-bar-status").TextContent.Trim().ShouldBeEmpty());
    }

    [Fact]
    public void PreviewsLoadedMeet()
    {
        // Arrange
        RegisterHttpClient();

        // Act
        IRenderedComponent<EditMeetPage> cut = _context.Render<EditMeetPage>(
            p => p.Add(c => c.Slug, "test-meet"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("#meet-preview h2").TextContent.ShouldBe("Test Meet");
            cut.Find("#meet-preview .meet-header-where").TextContent.ShouldBe("01.01.2024, Reykjavik");
        });
    }

    [Fact]
    public void SuggestsNoEarlierMeets_WhileTheNameIsTyped()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<EditMeetPage> cut = _context.Render<EditMeetPage>(
            p => p.Add(c => c.Slug, "test-meet"));
        cut.WaitForElement("form");

        // Act
        cut.Find("#title").Input("Test");

        // Assert
        cut.FindAll("[role='listbox']").ShouldBeEmpty();
        cut.Find("#title").HasAttribute("role").ShouldBeFalse();
        cut.Find("#title").HasAttribute("aria-expanded").ShouldBeFalse();
        _context.JSInterop.VerifyNotInvoke("Kraftresults.setupComboboxInput");
    }

    [Fact]
    public void LeavesWithoutAsking_AfterSuccessfulSave()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<EditMeetPage> cut = _context.Render<EditMeetPage>(
            p => p.Add(c => c.Slug, "test-meet"));
        cut.WaitForElement("form");
        cut.Find("#title").Input("Nýtt nafn");
        NavigationManager navigation = _context.Services.GetRequiredService<NavigationManager>();

        // Act
        cut.Find("form").Submit();

        // Assert
        Eventually.Assert(() => navigation.Uri.ShouldBe("http://localhost/meets/test-meet"));
        _context.JSInterop.VerifyNotInvoke("confirm");
    }

    [Fact]
    public void KeepsValuesAndShowsError_WhenSaveFails()
    {
        // Arrange
        RegisterHttpClient(putStatus: HttpStatusCode.InternalServerError);
        IRenderedComponent<EditMeetPage> cut = _context.Render<EditMeetPage>(
            p => p.Add(c => c.Slug, "test-meet"));
        cut.WaitForElement("form");
        cut.Find("#title").Input("Nýtt nafn");

        // Act
        cut.Find("form").Submit();

        // Assert
        cut.WaitForAssertion(() => cut.Find("#meet-form-error").TextContent.Trim().ShouldBe("Villa kom upp. Reyndu aftur síðar."));
        cut.Find("#title").GetAttribute("value").ShouldBe("Nýtt nafn");
        cut.Find(".save-bar-status").TextContent.Trim().ShouldBe("Óvistaðar breytingar");
    }

    [Fact]
    public void ShowsStoredRegistrationOpeningAndChampionship_WhenLoaded()
    {
        // Arrange
        RegisterHttpClient(registrationOpensOn: new DateOnly(2023, 12, 1), isChampionship: true);

        // Act
        IRenderedComponent<EditMeetPage> cut = _context.Render<EditMeetPage>(
            p => p.Add(c => c.Slug, "test-meet"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("#registration-opens-on").GetAttribute("value").ShouldBe("2023-12-01");
            cut.Find("#is-championship").GetAttribute("aria-checked").ShouldBe("true");
        });
    }

    [Fact]
    public void KeepsStoredRegistrationOpeningAndChampionship_WhenSaved()
    {
        // Arrange
        RegisterHttpClient(registrationOpensOn: new DateOnly(2023, 12, 1), isChampionship: true);
        IRenderedComponent<EditMeetPage> cut = _context.Render<EditMeetPage>(
            p => p.Add(c => c.Slug, "test-meet"));
        cut.WaitForElement("form");

        // Act
        cut.Find("form").Submit();

        // Assert
        Eventually.Assert(() =>
        {
            _sentCommand.ShouldNotBeNull();
            _sentCommand.RegistrationOpensOn.ShouldBe(new DateOnly(2023, 12, 1));
            _sentCommand.IsChampionship.ShouldBeTrue();
        });
    }

    [Fact]
    public void LeavesRegistrationOpeningEmpty_WhenStartDateChanges()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<EditMeetPage> cut = _context.Render<EditMeetPage>(
            p => p.Add(c => c.Slug, "test-meet"));
        cut.WaitForElement("form");

        // Act
        cut.Find("#start-date").Change("2027-02-06");

        // Assert
        cut.Find("#registration-opens-on").GetAttribute("value").ShouldBeNullOrEmpty();
    }

    [Fact]
    public void LeavesChampionshipOff_WhenTitleStartsWithChampionshipName()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<EditMeetPage> cut = _context.Render<EditMeetPage>(
            p => p.Add(c => c.Slug, "test-meet"));
        cut.WaitForElement("form");

        // Act
        cut.Find("#title").Input("Íslandsmeistaramót í kraftlyftingum");

        // Assert
        cut.Find("#is-championship").GetAttribute("aria-checked").ShouldBe("false");
    }

    [Fact]
    public void ShowsDeadlineUnderOpeningField_WhenServerRefusesOpening()
    {
        // Arrange
        RegisterHttpClient(
            registrationOpensOn: new DateOnly(2023, 12, 1),
            putStatus: HttpStatusCode.BadRequest,
            putErrorCode: ErrorCodes.MeetsRegistrationOpensAfterDeadline);
        IRenderedComponent<EditMeetPage> cut = _context.Render<EditMeetPage>(
            p => p.Add(c => c.Slug, "test-meet"));
        cut.WaitForElement("form");

        // Act
        cut.Find("form").Submit();

        // Assert
        cut.WaitForAssertion(() =>
            cut.Find("#registration-opens-on-hint[role='alert']").TextContent.ShouldBe("Skráning þarf að opna í síðasta lagi 11.12.2023, 21 degi fyrir mót."));
        cut.FindAll("#meet-form-error").ShouldBeEmpty();
        cut.Find("#registration-opens-on").GetAttribute("aria-invalid").ShouldBe("true");
    }

    [Fact]
    public void ShowsStoredAgeGroups_WhenLoaded()
    {
        // Arrange
        RegisterHttpClient(ageGroups: MeetAgeGroups.Juniors | MeetAgeGroups.Masters);

        // Act
        IRenderedComponent<EditMeetPage> cut = _context.Render<EditMeetPage>(
            p => p.Add(c => c.Slug, "test-meet"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("#age-group-juniors").HasAttribute("checked").ShouldBeTrue();
            cut.Find("#age-group-open").HasAttribute("checked").ShouldBeFalse();
            cut.Find("#age-group-masters").HasAttribute("checked").ShouldBeTrue();
            cut.Find(".save-bar-status").TextContent.Trim().ShouldBeEmpty();
        });
    }

    [Fact]
    public void KeepsAllThreeAgeGroups_WhenSaved()
    {
        // Arrange
        MeetAgeGroups everyGroup = MeetAgeGroups.Juniors | MeetAgeGroups.Open | MeetAgeGroups.Masters;
        RegisterHttpClient(ageGroups: everyGroup);
        IRenderedComponent<EditMeetPage> cut = _context.Render<EditMeetPage>(
            p => p.Add(c => c.Slug, "test-meet"));
        cut.WaitForElement("form");

        // Act
        cut.Find("form").Submit();

        // Assert
        Eventually.Assert(() =>
        {
            _sentCommand.ShouldNotBeNull();
            _sentCommand.AgeGroups.ShouldBe(everyGroup);
        });
    }

    [Fact]
    public void SendsNothingAndShowsError_WhenEveryGroupIsUnchecked()
    {
        // Arrange
        RegisterHttpClient(ageGroups: MeetAgeGroups.Open);
        IRenderedComponent<EditMeetPage> cut = _context.Render<EditMeetPage>(
            p => p.Add(c => c.Slug, "test-meet"));
        cut.WaitForElement("form");

        // Act
        cut.Find("#age-group-open").Change(false);
        cut.Find("form").Submit();

        // Assert
        cut.WaitForAssertion(() => cut.Find("#age-groups-error").TextContent.Trim().ShouldBe("Veldu að minnsta kosti einn hóp."));
        cut.Find("#age-groups").GetAttribute("aria-describedby").ShouldBe("age-groups-error");
        _sentCommand.ShouldBeNull();
    }

    [Fact]
    public void ClearsAgeGroupsError_WhenABoxIsChecked()
    {
        // Arrange
        RegisterHttpClient(ageGroups: MeetAgeGroups.Open);
        IRenderedComponent<EditMeetPage> cut = _context.Render<EditMeetPage>(
            p => p.Add(c => c.Slug, "test-meet"));
        cut.WaitForElement("form");
        cut.Find("#age-group-open").Change(false);
        cut.Find("form").Submit();
        cut.WaitForElement("#age-groups-error");

        // Act
        cut.Find("#age-group-masters").Change(true);

        // Assert
        cut.FindAll("#age-groups-error").ShouldBeEmpty();
        cut.Find("#age-groups").HasAttribute("aria-describedby").ShouldBeFalse();
    }

    [Fact]
    public void SendsCheckedGroups_AfterAgeGroupsErrorIsCleared()
    {
        // Arrange
        RegisterHttpClient(ageGroups: MeetAgeGroups.Open);
        IRenderedComponent<EditMeetPage> cut = _context.Render<EditMeetPage>(
            p => p.Add(c => c.Slug, "test-meet"));
        cut.WaitForElement("form");
        cut.Find("#age-group-open").Change(false);
        cut.Find("form").Submit();
        cut.WaitForElement("#age-groups-error");
        cut.Find("#age-group-juniors").Change(true);

        // Act
        cut.Find("form").Submit();

        // Assert
        Eventually.Assert(() =>
        {
            _sentCommand.ShouldNotBeNull();
            _sentCommand.AgeGroups.ShouldBe(MeetAgeGroups.Juniors);
        });
    }

    [Fact]
    public void ShowsAgeGroupsErrorUnderBoxes_WhenApiRefusesMissingGroups()
    {
        // Arrange
        RegisterHttpClient(putStatus: HttpStatusCode.BadRequest, putErrorCode: ErrorCodes.MeetsAgeGroupsRequired);
        IRenderedComponent<EditMeetPage> cut = _context.Render<EditMeetPage>(
            p => p.Add(c => c.Slug, "test-meet"));
        cut.WaitForElement("form");

        // Act
        cut.Find("form").Submit();

        // Assert
        cut.WaitForAssertion(() => cut.Find("#age-groups-error").TextContent.Trim().ShouldBe("Veldu að minnsta kosti einn hóp."));
        cut.Find("#age-groups").GetAttribute("aria-describedby").ShouldBe("age-groups-error");
        cut.FindAll("#meet-form-error").ShouldBeEmpty();
    }

    [Fact]
    public void ShowsEndDateMessage_WhenApiRefusesEndDate()
    {
        // Arrange
        RegisterHttpClient(putStatus: HttpStatusCode.BadRequest, putErrorCode: ErrorCodes.MeetsEndDateBeforeStartDate);
        IRenderedComponent<EditMeetPage> cut = _context.Render<EditMeetPage>(
            p => p.Add(c => c.Slug, "test-meet"));
        cut.WaitForElement("form");

        // Act
        cut.Find("form").Submit();

        // Assert
        cut.WaitForAssertion(() => cut.Find("#end-date-error[role='alert']").TextContent.Trim().ShouldBe("Lokadagsetning má ekki vera á undan dagsetningu."));
        cut.FindAll("#meet-form-error").ShouldBeEmpty();
    }

    [Fact]
    public void ShowsEndDateMessage_WhenEndDateBeforeStartDate()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<EditMeetPage> cut = _context.Render<EditMeetPage>(
            p => p.Add(c => c.Slug, "test-meet"));
        cut.WaitForElement("form");
        cut.Find("#end-date").Change("2023-12-31");

        // Act
        cut.Find("form").Submit();

        // Assert
        cut.Find("#end-date-error[role='alert']").TextContent.Trim().ShouldBe("Lokadagsetning má ekki vera á undan dagsetningu.");
        cut.Find("#end-date").GetAttribute("aria-describedby").ShouldBe("end-date-error");
    }

    [Fact]
    public void FocusesEndDate_WhenEndDateBeforeStartDate()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<EditMeetPage> cut = _context.Render<EditMeetPage>(
            p => p.Add(c => c.Slug, "test-meet"));
        cut.WaitForElement("form");
        cut.Find("#end-date").Change("2023-12-31");

        // Act
        cut.Find("form").Submit();

        // Assert
        string endDateId = cut.FindComponents<InputDate<DateOnly?>>()
            .Single(c => Equals(c.Instance.AdditionalAttributes?["id"], "end-date"))
            .Instance.Element.ShouldNotBeNull().Id;
        JSRuntimeInvocation lastFocus = _context.JSInterop.Invocations
            .Last(i => i.Identifier == "Blazor._internal.domWrapper.focus");
        lastFocus.Arguments[0].ShouldBeOfType<ElementReference>().Id.ShouldBe(endDateId);
    }

    [Fact]
    public void OffersOnlyOneSaveButton()
    {
        // Arrange
        RegisterHttpClient();

        // Act
        IRenderedComponent<EditMeetPage> cut = _context.Render<EditMeetPage>(
            p => p.Add(c => c.Slug, "test-meet"));
        cut.WaitForElement("form");

        // Assert
        cut.FindAll("#meet-save-and-another").ShouldBeEmpty();
        cut.FindAll(".save-bar button[type='submit']").Count.ShouldBe(1);
    }

    [Fact]
    public void ShowsDuplicateMessage_WhenApiRefusesDuplicateMeet()
    {
        // Arrange
        RegisterHttpClient(putStatus: HttpStatusCode.Conflict, putErrorCode: ErrorCodes.MeetsAlreadyExists);
        IRenderedComponent<EditMeetPage> cut = _context.Render<EditMeetPage>(
            p => p.Add(c => c.Slug, "test-meet"));
        cut.WaitForElement("form");

        // Act
        cut.Find("form").Submit();

        // Assert
        cut.WaitForAssertion(() => cut.Find("#meet-form-error").TextContent.Trim().ShouldBe("Mót með þessu nafni og dagsetningu er þegar til."));
        cut.FindAll("#age-groups-error").ShouldBeEmpty();
    }

    [Fact]
    public void ShowsGenericError_WhenApiAnswersAnotherConflict()
    {
        // Arrange
        RegisterHttpClient(putStatus: HttpStatusCode.Conflict, putErrorCode: ErrorCodes.MeetsLiftersChanged);
        IRenderedComponent<EditMeetPage> cut = _context.Render<EditMeetPage>(
            p => p.Add(c => c.Slug, "test-meet"));
        cut.WaitForElement("form");

        // Act
        cut.Find("form").Submit();

        // Assert
        cut.WaitForAssertion(() => cut.Find("#meet-form-error").TextContent.Trim().ShouldBe("Villa kom upp. Reyndu aftur síðar."));
    }

    [Fact]
    public void ShowsGroupInUseUnderBoxesAndKeepsBoxes_WhenApiRefusesRemovingAGroup()
    {
        // Arrange
        RegisterHttpClient(ageGroups: MeetAgeGroups.Juniors | MeetAgeGroups.Open, putStatus: HttpStatusCode.Conflict, putBody: InUse(new AgeGroupInUse(MeetAgeGroups.Juniors, 5)));
        IRenderedComponent<EditMeetPage> cut = _context.Render<EditMeetPage>(
            p => p.Add(c => c.Slug, "test-meet"));
        cut.WaitForElement("form");
        cut.Find("#age-group-juniors").Change(false);

        // Act
        cut.Find("form").Submit();

        // Assert
        cut.WaitForAssertion(() => cut.Find("#age-groups-error").TextContent.Trim()
            .ShouldBe("5 keppendur eru skráðir sem unglingar. Færðu þá í annan flokk eða fjarlægðu þá fyrst."));
        cut.Find("#age-groups").GetAttribute("aria-describedby").ShouldBe("age-groups-error");
        cut.Find("#age-group-juniors").HasAttribute("checked").ShouldBeFalse();
        cut.Find("#age-group-open").HasAttribute("checked").ShouldBeTrue();
        cut.FindAll("#meet-form-error").ShouldBeEmpty();
    }

    [Theory]
    [InlineData(MeetAgeGroups.Juniors, 1, "1 keppandi er skráður sem unglingur. Færðu keppandann í annan flokk eða fjarlægðu hann fyrst.")]
    [InlineData(MeetAgeGroups.Open, 1, "1 keppandi er skráður í opnum flokki. Færðu keppandann í annan flokk eða fjarlægðu hann fyrst.")]
    [InlineData(MeetAgeGroups.Masters, 1, "1 keppandi er skráður sem öldungur. Færðu keppandann í annan flokk eða fjarlægðu hann fyrst.")]
    [InlineData(MeetAgeGroups.Open, 5, "5 keppendur eru skráðir í opnum flokki. Færðu þá í annan flokk eða fjarlægðu þá fyrst.")]
    [InlineData(MeetAgeGroups.Masters, 5, "5 keppendur eru skráðir sem öldungar. Færðu þá í annan flokk eða fjarlægðu þá fyrst.")]
    [InlineData(MeetAgeGroups.Juniors, 21, "21 keppandi er skráður sem unglingur. Færðu þá í annan flokk eða fjarlægðu þá fyrst.")]
    [InlineData(MeetAgeGroups.Juniors, 11, "11 keppendur eru skráðir sem unglingar. Færðu þá í annan flokk eða fjarlægðu þá fyrst.")]
    public void ShowsGroupInUseInSingularOrPlural_WhenApiRefusesRemovingAGroup(MeetAgeGroups group, int athleteCount, string expected)
    {
        // Arrange
        RegisterHttpClient(ageGroups: MeetAgeGroups.Juniors | MeetAgeGroups.Open | MeetAgeGroups.Masters, putStatus: HttpStatusCode.Conflict, putBody: InUse(new AgeGroupInUse(group, athleteCount)));
        IRenderedComponent<EditMeetPage> cut = _context.Render<EditMeetPage>(
            p => p.Add(c => c.Slug, "test-meet"));
        cut.WaitForElement("form");

        // Act
        cut.Find("form").Submit();

        // Assert
        cut.WaitForAssertion(() => cut.Find("#age-groups-error").TextContent.Trim().ShouldBe(expected));
    }

    [Fact]
    public void ShowsOneSentencePerGroupInGroupOrder_WhenSeveralGroupsAreInUse()
    {
        // Arrange
        RegisterHttpClient(
            ageGroups: MeetAgeGroups.Juniors | MeetAgeGroups.Open | MeetAgeGroups.Masters,
            putStatus: HttpStatusCode.Conflict,
            putBody: InUse(new AgeGroupInUse(MeetAgeGroups.Masters, 2), new AgeGroupInUse(MeetAgeGroups.Juniors, 1)));
        IRenderedComponent<EditMeetPage> cut = _context.Render<EditMeetPage>(
            p => p.Add(c => c.Slug, "test-meet"));
        cut.WaitForElement("form");

        // Act
        cut.Find("form").Submit();

        // Assert
        cut.WaitForAssertion(() => cut.Find("#age-groups-error").TextContent.Trim()
            .ShouldBe("1 keppandi er skráður sem unglingur. 2 keppendur eru skráðir sem öldungar. Færðu þá í annan flokk eða fjarlægðu þá fyrst."));
    }

    [Fact]
    public void ClearsGroupInUseMessage_WhenABoxChanges()
    {
        // Arrange
        RegisterHttpClient(ageGroups: MeetAgeGroups.Juniors | MeetAgeGroups.Open, putStatus: HttpStatusCode.Conflict, putBody: InUse(new AgeGroupInUse(MeetAgeGroups.Juniors, 5)));
        IRenderedComponent<EditMeetPage> cut = _context.Render<EditMeetPage>(
            p => p.Add(c => c.Slug, "test-meet"));
        cut.WaitForElement("form");
        cut.Find("#age-group-juniors").Change(false);
        cut.Find("form").Submit();
        cut.WaitForElement("#age-groups-error");

        // Act
        cut.Find("#age-group-masters").Change(true);

        // Assert
        cut.FindAll("#age-groups-error").ShouldBeEmpty();
    }

    [Fact]
    public void KeepsAgeGroups_WhenTitleChanges()
    {
        // Arrange
        RegisterHttpClient(ageGroups: MeetAgeGroups.Open);
        IRenderedComponent<EditMeetPage> cut = _context.Render<EditMeetPage>(
            p => p.Add(c => c.Slug, "test-meet"));
        cut.WaitForElement("form");

        // Act
        cut.Find("#title").Input("Íslandsmeistaramót unglinga");

        // Assert
        cut.Find("#age-group-juniors").HasAttribute("checked").ShouldBeFalse();
        cut.Find("#age-group-open").HasAttribute("checked").ShouldBeTrue();
    }

    [Theory]
    [InlineData(false, 0, "Sætin reiknast af lyftunum", false)]
    [InlineData(false, 1, "Skráð sæti glatast og reiknast af lyftunum þegar þú vistar", true)]
    [InlineData(false, 2, "Sætin reiknast af lyftunum", false)]
    [InlineData(true, 0, "Sætin reiknast af lyftunum", false)]
    [InlineData(true, 1, "Reiknuð sæti hverfa þegar þú vistar og eru skráð á úrslitasíðunni", true)]
    [InlineData(true, 2, "Sætin reiknast af lyftunum", false)]
    public void SaysWhatSavingDoesToPlaces_WhenAutomaticPlacesIsSwitched(bool savedCalculatePlaces, int switches, string hint, bool emphasised)
    {
        // Arrange
        RegisterHttpClient(calculatePlaces: savedCalculatePlaces);
        IRenderedComponent<EditMeetPage> cut = _context.Render<EditMeetPage>(
            p => p.Add(c => c.Slug, "test-meet"));
        cut.WaitForElement("form");

        // Act
        for (int i = 0; i < switches; i++)
        {
            cut.Find("#calc-places").Click();
        }

        // Assert
        AngleSharp.Dom.IElement description = cut.Find($"#{cut.Find("#calc-places").GetAttribute("aria-describedby")}");
        description.TextContent.ShouldBe(hint);
        description.ClassList.Contains("is-change").ShouldBe(emphasised);
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    private static AgeGroupInUseResponse InUse(params AgeGroupInUse[] groups) =>
        new(ErrorCodes.MeetsAgeGroupInUse, "Refused.", groups);

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void RegisterNotFoundHttpClient() =>
        _context.Services.AddSingleton(new HttpClient(new NotFoundHttpMessageHandler()) { BaseAddress = new Uri("http://localhost") });

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void RegisterHttpClient(bool delay = false, bool isInternational = false, bool teamSettingsOn = false, HttpStatusCode putStatus = HttpStatusCode.OK, DateOnly? registrationOpensOn = null, bool isChampionship = false, string? putErrorCode = null, MeetAgeGroups ageGroups = MeetAgeGroups.Open, object? putBody = null, bool calculatePlaces = true)
    {
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        object? body = putBody ?? (putErrorCode is null ? null : new ErrorResponse(putErrorCode, "Refused."));
        EditMeetPageMockHandler handler = new(delay, isInternational, teamSettingsOn, putStatus, registrationOpensOn, isChampionship, body, ageGroups, calculatePlaces, command => _sentCommand = command);
        HttpClient httpClient = new(handler) { BaseAddress = new Uri("http://localhost") };
        _context.Services.AddSingleton(httpClient);
        _context.AddAuthorization();
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void RegisterNullMeetHttpClient()
    {
        NullMeetHttpMessageHandler handler = new();
        HttpClient httpClient = new(handler) { BaseAddress = new Uri("http://localhost") };
        _context.Services.AddSingleton(httpClient);
        _context.AddAuthorization();
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void RegisterFailingHttpClient()
    {
        FailingHttpMessageHandler handler = new();
        HttpClient httpClient = new(handler) { BaseAddress = new Uri("http://localhost") };
        _context.Services.AddSingleton(httpClient);
        _context.AddAuthorization();
    }

    private sealed class EditMeetPageMockHandler(
        bool delay,
        bool isInternational,
        bool teamSettingsOn,
        HttpStatusCode putStatus,
        DateOnly? registrationOpensOn,
        bool isChampionship,
        object? putBody,
        MeetAgeGroups ageGroups,
        bool calculatePlaces,
        Action<UpdateMeetCommand> onPut) : HttpMessageHandler
    {
        private readonly MeetDetails _meet = new(
            MeetId: 1,
            Title: "Test Meet",
            Slug: "test-meet",
            Location: "Reykjavik",
            Text: string.Empty,
            StartDate: new DateOnly(2024, 1, 1),
            EndDate: null,
            Type: "Powerlifting",
            MeetTypeId: 1,
            ResultMode: "Open",
            CalculatePlaces: calculatePlaces,
            IsInTeamCompetition: teamSettingsOn,
            ShowBodyWeight: false,
            PublishedInCalendar: false,
            PublishedResults: false,
            RecordsPossible: false,
            IsClassic: false,
            ShowTeamPoints: teamSettingsOn,
            Disciplines: [],
            PhotoCount: 0,
            IsUpcoming: false,
            IsInternational: isInternational,
            RegistrationOpensOn: registrationOpensOn,
            IsChampionship: isChampionship,
            AgeGroups: ageGroups,
            IsRegistrationOpen: false,
            ShowsRegistrations: false,
            IsOngoing: false);

        private readonly List<MeetTypeSummary> _meetTypes =
        [
            new(1, "Powerlifting", "Styrktarþraut", ["Squat", "Bench", "Deadlift"]),
        ];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (delay)
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }

            string path = request.RequestUri?.AbsolutePath ?? string.Empty;

            if (request.Method == HttpMethod.Put)
            {
                onPut((await request.Content!.ReadFromJsonAsync<UpdateMeetCommand>(cancellationToken))!);
                return putBody is null
                    ? new HttpResponseMessage(putStatus)
                    : new HttpResponseMessage(putStatus) { Content = JsonContent.Create(putBody, putBody.GetType()) };
            }

            if (path.StartsWith("/meets/types", StringComparison.OrdinalIgnoreCase))
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(_meetTypes),
                };
            }

            // An admin's meet bar after the meet.
            if (path.EndsWith("/management", StringComparison.Ordinal))
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(new MeetManagement(false, false, false, [], true, true)),
                };
            }

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(_meet),
            };
        }
    }

    private sealed class NullMeetHttpMessageHandler : HttpMessageHandler
    {
        private readonly List<MeetTypeSummary> _meetTypes =
        [
            new(1, "Powerlifting", "Styrktarþraut", ["Squat", "Bench", "Deadlift"]),
        ];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string path = request.RequestUri?.AbsolutePath ?? string.Empty;

            if (path.StartsWith("/meets/types", StringComparison.OrdinalIgnoreCase))
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(_meetTypes),
                });
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("null", System.Text.Encoding.UTF8, "application/json"),
            });
        }
    }
}
