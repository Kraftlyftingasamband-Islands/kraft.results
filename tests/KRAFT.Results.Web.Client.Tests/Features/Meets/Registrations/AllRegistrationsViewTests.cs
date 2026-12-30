using System.Net;
using System.Net.Http.Json;

using AngleSharp.Dom;
using Bunit;
using Bunit.TestDoubles;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.Contracts.Users;
using KRAFT.Results.Web.Client.Features.Meets.Registrations;
using KRAFT.Results.Web.Client.Features.Users.MyAthlete;
using KRAFT.Results.Web.Client.Features.Users.WaitingRequests;

using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Meets.Registrations;

public sealed class AllRegistrationsViewTests : IDisposable
{
    private const string MeetSlug = "islandsmot-2027";
    private static readonly DateOnly StartDate = new(2027, 2, 6);
    private static readonly NominationMarks NoMarks = new(false, false, false, [], null, new DateOnly(2027, 1, 6), false);

    private readonly BunitContext _context = new();
    private AdminHandler? _handler;

    [Fact]
    public void GlobalAdmin_SeesEveryClubsRegistrations_AlsoWhenAdministeringAClub()
    {
        // Arrange
        Register(Page(registered: [Katrin(), Emma()]), administeredClub: new CurrentUserClub("stjarnan", "Stjarnan"));

        // Act
        IRenderedComponent<ClubRegistrationsPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".all-registered-lifter").Count.ShouldBe(2));
        _handler!.Requested.ShouldContain($"/meets/{MeetSlug}/nominations/all");
        _handler.Requested.ShouldNotContain(p => p.Contains("?club=", StringComparison.Ordinal));
        cut.WaitForAssertion(() => cut.Find("nav.meet-bar a[aria-current='page']").TextContent.ShouldBe("Skráningar"));
        cut.FindAll("nav.meet-bar a")[0].GetAttribute("href").ShouldBe($"/meets/{MeetSlug}");
        cut.FindAll(".registrations-back").ShouldBeEmpty();
    }

    [Fact]
    public async Task MergesRequestsChangedElsewhere_WithoutMovingRows_AndLeavesTheRegisteredListAsShown()
    {
        // Arrange
        Register(Page(registered: [Katrin()], requests: [LiftersRequest(5, "Guðrún Helgadóttir"), LiftersRequest(6, "Sunna Pálsdóttir")]));
        await _context.Services.GetRequiredService<WaitingRequestsState>().RefreshAsync();
        IRenderedComponent<ClubRegistrationsPage> cut = Render();
        await cut.WaitForAssertionAsync(() => cut.FindAll(".nomination-request").Count.ShouldBe(2));

        // Act
        _handler!.Answer = Page(registered: [Katrin(), Emma()], requests: [LiftersRequest(7, "Arna Kristjánsdóttir"), LiftersRequest(6, "Sunna Pálsdóttir")]);
        await _context.Services.GetRequiredService<WaitingRequestsState>().RefreshAsync();

        // Assert
        await cut.WaitForAssertionAsync(() => cut.FindAll(".nomination-request").Count.ShouldBe(3));
        IReadOnlyList<IElement> rows = cut.FindAll(".nomination-request");
        rows.Select(r => r.QuerySelector(".claim-row-title")!.TextContent).ShouldBe(["Guðrún Helgadóttir", "Sunna Pálsdóttir", "Arna Kristjánsdóttir"]);
        rows.Select(r => LiveClass(r)).ShouldBe(["claim-row--answered", null, "claim-row--new"]);
        rows[0].QuerySelector(".claim-row-meta .claim-pill")!.TextContent.ShouldBe("Þegar svarað");
        cut.Find("h2#beidnir + .claim-pill--count").TextContent.ShouldBe("2");
        cut.FindAll(".all-registered-lifter").Count.ShouldBe(1);
    }

    [Fact]
    public void ListsClubAgeCategoryWeightClassAndKennitala()
    {
        // Arrange
        Register(Page(registered: [Katrin()]));

        // Act
        IRenderedComponent<ClubRegistrationsPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".all-registered-lifter").Count.ShouldBe(1));
        cut.Find(".all-registered-lifter .claim-row-meta").TextContent.ShouldBe("Stjarnan · Opinn flokkur · 63 kg · 050505-0000");
        cut.FindAll(".all-registered-lifter button").Select(b => b.TextContent).ShouldBe(["Breyta", "Fjarlægja"]);
    }

    [Fact]
    public void ListsLifterWithoutClubAsNoClub_WithMarks()
    {
        // Arrange
        Register(Page(registered: [Emma()]));

        // Act
        IRenderedComponent<ClubRegistrationsPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".all-registered-lifter").Count.ShouldBe(1));
        cut.Find(".all-registered-lifter .claim-row-meta").TextContent.ShouldStartWith("Ekkert félag · Opinn flokkur · 69 kg");
        cut.FindAll(".all-registered-lifter .nomination-mark").Select(m => m.TextContent).ShouldBe(
            ["Skráð eftir frest", "Kennitölu vantar", "Undanþága stjórnar"]);
    }

    [Fact]
    public void MarksJoiningDateTheClubEntered_WithBothDates()
    {
        // Arrange
        ClubEnteredStartDate entered = new("felag", new DateTime(2027, 1, 10, 12, 0, 0, DateTimeKind.Utc), new DateOnly(2026, 9, 1), new DateOnly(2026, 12, 1));
        Register(Page(registered: [Katrin() with { ClubEntered = entered }]));

        // Act
        IRenderedComponent<ClubRegistrationsPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".all-registered-lifter").Count.ShouldBe(1));
        cut.Find(".all-registered-lifter .club-entered-mark").TextContent.ShouldBe("Skráð af félagi");
        cut.Find(".all-registered-lifter .club-entered-dates").TextContent.Trim().ShouldBe("í félaginu frá 01.09.2026, var 01.12.2026");
    }

    [Fact]
    public void MarksJoiningDateTheClubEntered_WithoutEarlierDate()
    {
        // Arrange
        ClubEnteredStartDate entered = new("felag", new DateTime(2027, 1, 10, 12, 0, 0, DateTimeKind.Utc), new DateOnly(2026, 9, 1), null);
        Register(Page(registered: [Katrin() with { ClubEntered = entered }]));

        // Act
        IRenderedComponent<ClubRegistrationsPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".all-registered-lifter").Count.ShouldBe(1));
        cut.Find(".all-registered-lifter .club-entered-dates").TextContent.Trim().ShouldBe("í félaginu frá 01.09.2026");
    }

    [Fact]
    public void ShowsNoClubMark_WhenKraftEnteredTheDate()
    {
        // Arrange
        Register(Page(registered: [Katrin()]));

        // Act
        IRenderedComponent<ClubRegistrationsPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".all-registered-lifter").Count.ShouldBe(1));
        cut.FindAll(".club-entered-mark").ShouldBeEmpty();
    }

    [Fact]
    public void MarksRegistrationDidNotCompete()
    {
        // Arrange
        Register(Page(registered: [Katrin() with { Marks = NoMarks with { DidNotCompete = true } }]));

        // Act
        IRenderedComponent<ClubRegistrationsPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".all-registered-lifter").Count.ShouldBe(1));
        cut.FindAll(".all-registered-lifter .nomination-mark").Select(m => m.TextContent).ShouldBe(["Keppti ekki"]);
    }

    [Fact]
    public void HidesActions_WhenLifterHasResult()
    {
        // Arrange
        Register(Page(registered: [Katrin() with { CanChange = false }]));

        // Act
        IRenderedComponent<ClubRegistrationsPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".all-registered-lifter").Count.ShouldBe(1));
        cut.FindAll(".all-registered-lifter button").ShouldBeEmpty();
    }

    [Fact]
    public void ShowsOnlyChange_WhenLifterHasResultButKennitalaIsMissing()
    {
        // Arrange
        Register(Page(registered: [Emma() with { CanChange = false }]));

        // Act
        IRenderedComponent<ClubRegistrationsPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".all-registered-lifter").Count.ShouldBe(1));
        cut.FindAll(".all-registered-lifter button").Select(b => b.TextContent).ShouldBe(["Breyta"]);
    }

    [Fact]
    public void ChangeDialog_OffersKennitala_WhenItIsMissing()
    {
        // Arrange
        Register(Page(registered: [Emma()]));
        IRenderedComponent<ClubRegistrationsPage> cut = Render();
        cut.WaitForAssertion(() => cut.FindAll(".all-registered-lifter").Count.ShouldBe(1));

        // Act
        cut.Find(".all-registered-change").Click();

        // Assert
        cut.Find("#change-nomination-dialog-kennitala");
        cut.Find("#change-nomination-dialog select[aria-label=Þyngdarflokkur]").HasAttribute("disabled").ShouldBeFalse();
    }

    [Fact]
    public void ChangeDialog_HasNoKennitalaField_WhenLifterHasOne()
    {
        // Arrange
        Register(Page(registered: [Katrin()]));
        IRenderedComponent<ClubRegistrationsPage> cut = Render();
        cut.WaitForAssertion(() => cut.FindAll(".all-registered-lifter").Count.ShouldBe(1));

        // Act
        cut.Find(".all-registered-change").Click();

        // Assert
        cut.FindAll("#change-nomination-dialog-kennitala").ShouldBeEmpty();
    }

    [Fact]
    public void ChangeDialog_LocksClassesWithResultReason_AndSavesOnlyKennitala_WhenLifterHasResult()
    {
        // Arrange
        Register(Page(registered: [Emma() with { CanChange = false }]));
        IRenderedComponent<ClubRegistrationsPage> cut = Render();
        cut.WaitForAssertion(() => cut.FindAll(".all-registered-lifter").Count.ShouldBe(1));
        cut.Find(".all-registered-change").Click();

        // Act
        cut.Find("#change-nomination-dialog-kennitala").Input("0808082390");
        cut.Find("#change-nomination-dialog form").Submit();

        // Assert
        cut.Find("#change-nomination-dialog-locked").TextContent.ShouldBe("Keppandinn er þegar skráður í úrslit mótsins");
        cut.Find("#change-nomination-dialog select[aria-label=Aldursflokkur]").HasAttribute("disabled").ShouldBeTrue();
        cut.Find("#change-nomination-dialog select[aria-label=Þyngdarflokkur]").HasAttribute("disabled").ShouldBeTrue();
        cut.WaitForAssertion(() => _handler!.Requested.Count(r => r == $"/meets/{MeetSlug}/nominations/all").ShouldBe(2));
        _handler!.Sent.ShouldBe(["PUT /athletes/emma/kennitala {\"kennitala\":\"0808082390\"}"]);
    }

    [Fact]
    public void ChangeDialog_KeepsSaveOff_WithAKennitalaTyped_WhenTheAgeCategoryChangeClearedTheClass()
    {
        // Arrange
        IRenderedComponent<ClubRegistrationsPage> cut = OpenChangeDialog(EmmaInJuniorsOnlyClass());

        // Act
        cut.Find("#change-nomination-dialog-kennitala").Input("0808082390");
        cut.Find("#change-nomination-dialog-age").Change("open");

        // Assert
        cut.Find("#change-nomination-dialog-weight").GetAttribute("value").ShouldBe(string.Empty);
        cut.Find("#change-nomination-dialog button[type=submit]").HasAttribute("disabled").ShouldBeTrue();
    }

    [Fact]
    public void ChangeDialog_MovesTheCursorToTheClass_AndSendsNothing_WhenTheAgeCategoryChangeClearedTheClass()
    {
        // Arrange
        IRenderedComponent<ClubRegistrationsPage> cut = OpenChangeDialog(EmmaInJuniorsOnlyClass());
        cut.Find("#change-nomination-dialog-kennitala").Input("0808082390");
        cut.Find("#change-nomination-dialog-age").Change("open");

        // Act
        cut.Find("#change-nomination-dialog form").Submit();

        // Assert
        _context.JSInterop.VerifyInvoke("Kraftresults.focusElement").Arguments.ShouldBe(["change-nomination-dialog-weight"]);
        _handler!.Sent.ShouldBeEmpty();
    }

    [Fact]
    public void ChangeDialog_SendsKennitalaAndThenClasses_WhenAClassIsChosenAfterItWasCleared()
    {
        // Arrange
        IRenderedComponent<ClubRegistrationsPage> cut = OpenChangeDialog(EmmaInJuniorsOnlyClass());
        cut.Find("#change-nomination-dialog-kennitala").Input("0808082390");
        cut.Find("#change-nomination-dialog-age").Change("open");
        cut.Find("#change-nomination-dialog-weight").Change("4");

        // Act
        cut.Find("#change-nomination-dialog form").Submit();

        // Assert
        cut.WaitForAssertion(() => _handler!.Sent.ShouldBe(
        [
            "PUT /athletes/emma/kennitala {\"kennitala\":\"0808082390\"}",
            $"PUT /meets/{MeetSlug}/nominations/8 {{\"ageCategorySlug\":\"open\",\"weightCategoryId\":4}}",
        ]));
    }

    [Fact]
    public void ChangeDialog_SavesAKennitalaAlone_WhenTheAgeCategoryIsUnchanged_AndNoClassIsChosen()
    {
        // Arrange
        IRenderedComponent<ClubRegistrationsPage> cut = OpenChangeDialog(EmmaInJuniorsOnlyClass());
        cut.Find("#change-nomination-dialog-weight").Change(string.Empty);
        cut.Find("#change-nomination-dialog-kennitala").Input("0808082390");

        // Act
        cut.Find("#change-nomination-dialog form").Submit();

        // Assert
        cut.WaitForAssertion(() => _handler!.Sent.ShouldBe(["PUT /athletes/emma/kennitala {\"kennitala\":\"0808082390\"}"]));
    }

    [Fact]
    public void ChangeDialog_SavesAKennitalaAlone_WhenTheOnlyOfferedAgeCategoryReplacedTheStoredOne()
    {
        // Arrange
        IRenderedComponent<ClubRegistrationsPage> cut = OpenChangeDialog(Emma() with { AgeCategorySlug = "junior", WeightCategoryId = 5 });
        cut.Find("#change-nomination-dialog-weight").GetAttribute("value").ShouldBe(string.Empty);
        cut.Find("#change-nomination-dialog-kennitala").Input("0808082390");

        // Act
        cut.Find("#change-nomination-dialog form").Submit();

        // Assert
        cut.WaitForAssertion(() => _handler!.Sent.ShouldBe(["PUT /athletes/emma/kennitala {\"kennitala\":\"0808082390\"}"]));
    }

    [Fact]
    public void ChangeDialog_MovesTheCursorToTheClass_WhenNothingIsTyped_AndNoClassIsChosen()
    {
        // Arrange
        IRenderedComponent<ClubRegistrationsPage> cut = OpenChangeDialog(EmmaInJuniorsOnlyClass());
        cut.Find("#change-nomination-dialog-weight").Change(string.Empty);

        // Act
        cut.Find("#change-nomination-dialog form").Submit();

        // Assert
        _context.JSInterop.VerifyInvoke("Kraftresults.focusElement").Arguments.ShouldBe(["change-nomination-dialog-weight"]);
        _handler!.Sent.ShouldBeEmpty();
    }

    [Fact]
    public void ChangeDialog_LeavesTheCursor_WhenNothingIsTyped_AndTheClassesCannotChange()
    {
        // Arrange
        IRenderedComponent<ClubRegistrationsPage> cut = OpenChangeDialog(Emma() with { CanChange = false, AgeCategorySlug = "junior", WeightCategoryId = 5 });

        // Act
        cut.Find("#change-nomination-dialog form").Submit();

        // Assert
        _context.JSInterop.VerifyNotInvoke("Kraftresults.focusElement");
        _handler!.Sent.ShouldBeEmpty();
    }

    [Fact]
    public void ChangeDialog_SecondSubmitWhileSaving_SendsOnce()
    {
        // Arrange
        IRenderedComponent<ClubRegistrationsPage> cut = OpenChangeDialog(Katrin());
        TaskCompletionSource hold = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _handler!.HoldChanges = hold;
        cut.Find("#change-nomination-dialog-weight").Change("4");

        // Act
        cut.Find("#change-nomination-dialog form").Submit();
        cut.Find("#change-nomination-dialog form").Submit();
        hold.SetResult();

        // Assert
        cut.WaitForAssertion(() => _handler.Requested.Count(r => r == $"/meets/{MeetSlug}/nominations/all").ShouldBe(2));
        _handler.Sent.ShouldBe([$"PUT /meets/{MeetSlug}/nominations/7 {{\"ageCategorySlug\":\"open\",\"weightCategoryId\":4}}"]);
    }

    [Fact]
    public void ChangeDialog_SetsUpEnterInTheClassFields()
    {
        // Act
        OpenChangeDialog(Katrin());

        // Assert
        _context.JSInterop.Invocations["Kraftresults.setupEnterSubmit"].Count(i => i.Arguments[0] is "change-nomination-dialog").ShouldBe(1);
    }

    [Fact]
    public void ShowsTitleSkraningar_ForGlobalAdmin()
    {
        Register(Page());

        IRenderedComponent<ClubRegistrationsPage> cut = Render();

        cut.WaitForAssertion(() => cut.Find(".page-header h1").TextContent.ShouldBe("Skráningar"));
        cut.FindAll("h1").Count.ShouldBe(1);
    }

    [Fact]
    public void NeedsAttentionToggle_ShowsOnlyThoseNeedingIt_AndExposesPressedState()
    {
        Register(Page(registered: [Katrin(), Emma()]));
        IRenderedComponent<ClubRegistrationsPage> cut = Render();
        cut.WaitForAssertion(() => cut.FindAll(".all-registered-lifter").Count.ShouldBe(2));
        IElement toggle = cut.Find(".all-registrations-attention");
        toggle.TextContent.ShouldBe("Þarf að skoða (1)");
        toggle.GetAttribute("aria-pressed").ShouldBe("false");

        toggle.Click();

        cut.Find(".all-registrations-attention").GetAttribute("aria-pressed").ShouldBe("true");
        cut.FindAll(".all-registered-lifter .claim-row-title").Select(t => t.TextContent).ShouldBe(["Emma Guest"]);
        cut.Find(".all-registrations-count").TextContent.ShouldBe("1 af 2");
    }

    [Fact]
    public void NeedsAttentionToggle_IsDisabled_WhenNobodyNeedsIt()
    {
        Register(Page(registered: [Katrin()]));

        IRenderedComponent<ClubRegistrationsPage> cut = Render();

        cut.WaitForAssertion(() => cut.Find(".all-registrations-attention").TextContent.ShouldBe("Þarf að skoða (0)"));
        cut.Find(".all-registrations-attention").HasAttribute("disabled").ShouldBeTrue();
    }

    [Fact]
    public void Search_MatchesNameIgnoringCase()
    {
        Register(Page(registered: [Katrin(), Emma()]));
        IRenderedComponent<ClubRegistrationsPage> cut = Render();
        cut.WaitForAssertion(() => cut.FindAll(".all-registered-lifter").Count.ShouldBe(2));

        cut.Find(".all-registrations-search").Input(" EMMA ");

        cut.FindAll(".all-registered-lifter .claim-row-title").Select(t => t.TextContent).ShouldBe(["Emma Guest"]);
        cut.Find(".all-registrations-count").TextContent.ShouldBe("1 af 2");
    }

    [Fact]
    public void ClubPicker_ListsClubsWithCounts_AndFilters()
    {
        Register(Page(registered: [Katrin(), Emma()]));
        IRenderedComponent<ClubRegistrationsPage> cut = Render();
        cut.WaitForAssertion(() => cut.FindAll(".all-registered-lifter").Count.ShouldBe(2));

        cut.Find(".all-registrations-club").QuerySelectorAll("option").Select(o => o.TextContent)
            .ShouldBe(["Öll félög (2)", "Stjarnan (1)", "Ekkert félag (1)"]);
        cut.Find(".all-registrations-club").Change("Stjarnan");

        cut.FindAll(".all-registered-lifter .claim-row-title").Select(t => t.TextContent).ShouldBe(["Katrín Jónsdóttir"]);
    }

    [Fact]
    public void Filters_Combine_AndEmptyResultSaysSo()
    {
        Register(Page(registered: [Katrin(), Emma()]));
        IRenderedComponent<ClubRegistrationsPage> cut = Render();
        cut.WaitForAssertion(() => cut.FindAll(".all-registered-lifter").Count.ShouldBe(2));

        cut.Find(".all-registrations-club").Change("Stjarnan");
        cut.Find(".all-registrations-attention").Click();

        cut.FindAll(".all-registered-lifter").ShouldBeEmpty();
        cut.Find(".all-registrations-none").TextContent.Trim().ShouldBe("Enginn skráður fannst");
        cut.Find(".all-registrations-count").TextContent.ShouldBe("0 af 2");
    }

    [Fact]
    public void RegisteredAfterDeadline_IsNeutralPill()
    {
        Register(Page(registered: [Emma()]));

        IRenderedComponent<ClubRegistrationsPage> cut = Render();

        cut.WaitForAssertion(() => cut.FindAll(".all-registered-lifter").Count.ShouldBe(1));
        IElement mark = cut.FindAll(".nomination-mark").Single(m => m.TextContent == "Skráð eftir frest");
        mark.ClassList.ShouldNotContain("claim-pill--waiting");
    }

    [Theory]
    [InlineData(NominationWindow.Open, "Skrá keppanda")]
    [InlineData(NominationWindow.Closed, "Skrá keppanda eftir frest")]
    public void RegisterButton_SaysWhenItIsAfterDeadline(NominationWindow window, string expected)
    {
        // Arrange
        Register(Page() with { Window = window });

        // Act
        IRenderedComponent<ClubRegistrationsPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".all-registrations-register").TextContent.ShouldBe(expected));
    }

    [Fact]
    public void HidesRegisterButton_OnceMeetHasStarted()
    {
        // Arrange
        Register(Page() with { Window = NominationWindow.Closed, CanRegister = false });

        // Act
        IRenderedComponent<ClubRegistrationsPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".claims-heading").Count.ShouldBe(1));
        cut.FindAll(".all-registrations-register").ShouldBeEmpty();
    }

    [Fact]
    public void RemoveDialog_SendsReason()
    {
        // Arrange
        Register(Page(registered: [Katrin()]));
        IRenderedComponent<ClubRegistrationsPage> cut = Render();
        cut.WaitForAssertion(() => cut.FindAll(".all-registered-lifter").Count.ShouldBe(1));
        cut.Find(".all-registered-remove").Click();
        cut.Find("#remove-nomination-dialog button[type=submit]").HasAttribute("disabled").ShouldBeTrue();

        // Act
        cut.Find("#remove-nomination-dialog input").Input("Í keppnisbanni");
        cut.Find("#remove-nomination-dialog form").Submit();

        // Assert
        cut.WaitForAssertion(() => _handler!.Sent.ShouldBe(
            [$"POST /meets/{MeetSlug}/nominations/7/removal {{\"reason\":\"\\u00CD keppnisbanni\"}}"]));
    }

    [Fact]
    public void RemoveDialog_NamesLifterAndClass()
    {
        // Arrange
        Register(Page(registered: [Katrin()]));
        IRenderedComponent<ClubRegistrationsPage> cut = Render();
        cut.WaitForAssertion(() => cut.FindAll(".all-registered-lifter").Count.ShouldBe(1));

        // Act
        cut.Find(".all-registered-remove").Click();

        // Assert
        cut.Find("#remove-nomination-dialog-title").TextContent.ShouldBe("Fjarlægja skráningu");
        cut.Find("#remove-nomination-dialog .nomination-dialog-lifter").TextContent.ShouldBe("Katrín Jónsdóttir, 63 kg");
    }

    [Fact]
    public void RegisterDialog_ShowsExemptionBox_OnlyWhenNeeded_AndSendsIt()
    {
        // Arrange
        Register(Page() with { Window = NominationWindow.Closed });
        _handler!.CheckAnswer = Check(refusals: [ErrorCodes.NominationsMembershipTooShort], needsBoardExemption: true);
        IRenderedComponent<ClubRegistrationsPage> cut = Render();
        cut.WaitForAssertion(() => cut.FindAll(".all-registrations-register").Count.ShouldBe(1));
        cut.Find(".all-registrations-register").Click();

        // Act
        cut.Find("#register-lifter-dialog-search").Input("Rak");
        cut.WaitForAssertion(() => cut.FindAll("#register-lifter-dialog .nomination-dialog-result").Count.ShouldBe(1));
        cut.Find("#register-lifter-dialog .nomination-dialog-result").Click();
        cut.WaitForAssertion(() => cut.FindAll("#register-lifter-dialog .nomination-dialog-exemption").Count.ShouldBe(1));
        cut.Find("#register-lifter-dialog select[id$=weight]").Change("3");
        cut.Find("#register-lifter-dialog button[type=submit]").HasAttribute("disabled").ShouldBeTrue();
        cut.Find("#register-lifter-dialog .nomination-dialog-why").TextContent.ShouldBe(
            "Byrjaði í félagi 01.12.2026. Þarf að hafa verið í félagi frá 06.01.2027.");
        cut.Find("#register-lifter-dialog .nomination-dialog-exemption input").Change(true);
        cut.Find("#register-lifter-dialog form").Submit();

        // Assert
        cut.Find("#register-lifter-dialog-title").TextContent.ShouldBe("Skrá keppanda eftir frest");
        cut.WaitForAssertion(() => _handler.Sent.ShouldBe(
            [$"POST /meets/{MeetSlug}/nominations {{\"athleteSlug\":\"rakel\",\"ageCategorySlug\":\"open\",\"weightCategoryId\":3,\"hasBoardExemption\":true}}"]));
    }

    [Fact]
    public void RegisterDialog_HasNoExemptionBox_ForEligibleLifter()
    {
        // Arrange
        Register(Page());
        _handler!.CheckAnswer = Check(refusals: [], needsBoardExemption: false);
        IRenderedComponent<ClubRegistrationsPage> cut = Render();
        cut.WaitForAssertion(() => cut.FindAll(".all-registrations-register").Count.ShouldBe(1));
        cut.Find(".all-registrations-register").Click();
        cut.Find("#register-lifter-dialog-search").Input("Rak");
        cut.WaitForAssertion(() => cut.FindAll("#register-lifter-dialog .nomination-dialog-result").Count.ShouldBe(1));

        // Act
        cut.Find("#register-lifter-dialog .nomination-dialog-result").Click();
        cut.WaitForAssertion(() => cut.FindAll("#register-lifter-dialog select").Count.ShouldBe(2));
        cut.Find("#register-lifter-dialog select[id$=weight]").Change("3");

        // Assert
        cut.FindAll("#register-lifter-dialog .nomination-dialog-exemption").ShouldBeEmpty();
        cut.Find("#register-lifter-dialog button[type=submit]").HasAttribute("disabled").ShouldBeFalse();
    }

    [Fact]
    public void RegisterDialog_RefusesBannedLifter_WithoutExemptionBox()
    {
        // Arrange
        Register(Page());
        _handler!.CheckAnswer = Check(refusals: [ErrorCodes.NominationsAthleteBanned], needsBoardExemption: false) with { Options = [] };
        IRenderedComponent<ClubRegistrationsPage> cut = Render();
        cut.WaitForAssertion(() => cut.FindAll(".all-registrations-register").Count.ShouldBe(1));
        cut.Find(".all-registrations-register").Click();
        cut.Find("#register-lifter-dialog-search").Input("Rak");
        cut.WaitForAssertion(() => cut.FindAll("#register-lifter-dialog .nomination-dialog-result").Count.ShouldBe(1));

        // Act
        cut.Find("#register-lifter-dialog .nomination-dialog-result").Click();

        // Assert
        cut.WaitForAssertion(() => cut.Find("#register-lifter-dialog .nomination-dialog-why").TextContent.ShouldBe("Í keppnisbanni á mótsdegi."));
        cut.FindAll("#register-lifter-dialog .nomination-dialog-exemption").ShouldBeEmpty();
        cut.Find("#register-lifter-dialog button[type=submit]").HasAttribute("disabled").ShouldBeTrue();
    }

    [Fact]
    public void RegisterDialog_StaysOpen_AndTheListBehindItIsUpdated_AfterTwoRegistrationsInARow()
    {
        // Arrange
        Register(Page());
        _handler!.CheckAnswer = Check(refusals: [], needsBoardExemption: false);
        IRenderedComponent<ClubRegistrationsPage> cut = Render();
        cut.WaitForAssertion(() => cut.FindAll(".all-registrations-register").Count.ShouldBe(1));
        cut.Find(".all-registrations-register").Click();
        _handler.Answer = Page(registered: [Katrin()]);
        RegisterRakel(cut);
        cut.WaitForAssertion(() => cut.FindAll(".all-registered-lifter").Count.ShouldBe(1));
        _handler.Answer = Page(registered: [Katrin(), Emma()]);

        // Act
        RegisterRakel(cut);

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".all-registered-lifter").Count.ShouldBe(2));
        _handler.Sent.Count.ShouldBe(2);
        cut.Find("#register-lifter-dialog .nomination-dialog-saved").TextContent.ShouldBe("Skráning vistuð: Rakel Óladóttir");
        _context.JSInterop.VerifyNotInvoke("Kraftresults.closeDialog");
    }

    [Fact]
    public void RegisterDialog_StaysOpen_WhenTheListBehindItCannotBeReloaded()
    {
        // Arrange
        Register(Page());
        _handler!.CheckAnswer = Check(refusals: [], needsBoardExemption: false);
        IRenderedComponent<ClubRegistrationsPage> cut = Render();
        cut.WaitForAssertion(() => cut.FindAll(".all-registrations-register").Count.ShouldBe(1));
        cut.Find(".all-registrations-register").Click();
        _handler.HoldLoads = true;
        RegisterRakel(cut);
        Eventually.Assert(() => _handler.HeldLoads.ShouldBe(1));

        // Act
        _handler.FailLoad(0);

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".error-state").Count.ShouldBe(1));
        cut.Find("#register-lifter-dialog .nomination-dialog-saved").TextContent.ShouldBe("Skráning vistuð: Rakel Óladóttir");
        cut.Find("#register-lifter-dialog-search").ShouldNotBeNull();
    }

    [Fact]
    public void ShowsTheNewestReload_WhenAnOlderOneArrivesAfterIt()
    {
        // Arrange
        NominationRequest[] requests = [LiftersRequest(12, "Jón Jónsson"), LiftersRequest(13, "Anna Sigurðardóttir")];
        Register(Page(requests: requests));
        IRenderedComponent<ClubRegistrationsPage> cut = Render();
        ApproveBothWithReloadsHeld(cut);
        _handler!.AnswerLoad(1, Page(registered: [Katrin(), Emma()], requests: requests));
        cut.WaitForAssertion(() => IsFree(cut.FindAll(".nomination-request")[1]).ShouldBeTrue());

        // Act
        _handler.AnswerLoad(0, Page(registered: [Katrin()], requests: requests));

        // Assert
        cut.WaitForAssertion(() => IsFree(cut.FindAll(".nomination-request")[0]).ShouldBeTrue());
        cut.FindAll(".all-registered-lifter").Count.ShouldBe(2);
    }

    [Fact]
    public void KeepsTheNewestReload_WhenAnOlderOneFailsAfterIt()
    {
        // Arrange
        NominationRequest[] requests = [LiftersRequest(12, "Jón Jónsson"), LiftersRequest(13, "Anna Sigurðardóttir")];
        Register(Page(requests: requests));
        IRenderedComponent<ClubRegistrationsPage> cut = Render();
        ApproveBothWithReloadsHeld(cut);
        _handler!.AnswerLoad(1, Page(registered: [Katrin(), Emma()], requests: requests));
        cut.WaitForAssertion(() => IsFree(cut.FindAll(".nomination-request")[1]).ShouldBeTrue());

        // Act
        _handler.FailLoad(0);

        // Assert
        cut.WaitForAssertion(() => (cut.FindAll(".error-state").Count > 0 || IsFree(cut.FindAll(".nomination-request")[0])).ShouldBeTrue());
        cut.FindAll(".error-state").ShouldBeEmpty();
        cut.FindAll(".all-registered-lifter").Count.ShouldBe(2);
    }

    public void Dispose()
    {
        _context.Dispose();
        _handler?.Dispose();
    }

    private static AdminRegisteredLifter Katrin() => new(
        7,
        "katrin",
        "Katrín Jónsdóttir",
        "Stjarnan",
        "open",
        "Opinn flokkur",
        3,
        "63",
        "050505-0000",
        CanChange: true,
        [new NominationAgeCategoryOption("open", "Opinn flokkur", [new(3, "63"), new(4, "69")])],
        NoMarks);

    private static AdminRegisteredLifter Emma() => new(
        8,
        "emma",
        "Emma Guest",
        ClubTitle: null,
        "open",
        "Opinn flokkur",
        4,
        "69",
        Kennitala: null,
        CanChange: true,
        [new NominationAgeCategoryOption("open", "Opinn flokkur", [new(3, "63"), new(4, "69")])],
        NoMarks with { RegisteredAfterDeadline = true, HasBoardExemption = true, KennitalaMissing = true });

    // Registered in a class only juniors have, so choosing the open class clears it.
    private static AdminRegisteredLifter EmmaInJuniorsOnlyClass() => Emma() with
    {
        AgeCategorySlug = "junior",
        AgeCategory = "Unglingaflokkur",
        WeightCategoryId = 5,
        WeightCategory = "47",
        Options =
        [
            new NominationAgeCategoryOption("junior", "Unglingaflokkur", [new(5, "47"), new(3, "63"), new(4, "69")]),
            new NominationAgeCategoryOption("open", "Opinn flokkur", [new(3, "63"), new(4, "69")]),
        ],
    };

    private static NominationCandidateCheck Check(IReadOnlyList<string> refusals, bool needsBoardExemption) => new(
        "rakel",
        "Rakel Óladóttir",
        "Massi",
        refusals,
        needsBoardExemption,
        new DateOnly(2026, 12, 1),
        new DateOnly(2027, 1, 6),
        [new NominationAgeCategoryOption("open", "Opinn flokkur", [new(3, "63"), new(4, "69")])]);

    private static string? LiveClass(IElement row) =>
        row.ClassList.FirstOrDefault(c => c is "claim-row--answered" or "claim-row--new");

    private static NominationRequest LiftersRequest(int id, string name) => new(
        id,
        $"lifter-{id}",
        name,
        2006,
        "Stjarnan",
        new DateOnly(2027, 1, 2),
        "open",
        "Opinn flokkur",
        4,
        "69",
        [new NominationAgeCategoryOption("open", "Opinn flokkur", [new(3, "63"), new(4, "69")])]);

    private static AllMeetNominations Page(IReadOnlyList<AdminRegisteredLifter>? registered = null, IReadOnlyList<NominationRequest>? requests = null) =>
        new(
            MeetSlug,
            "Íslandsmeistaramót unglinga",
            StartDate,
            IsChampionship: false,
            MeetAgeGroups.None,
            new DateOnly(2026, 12, 6),
            RegistrationDeadlines.For(StartDate),
            NominationWindow.Open,
            CanRegister: true,
            registered ?? [],
            requests ?? []);

    private static bool IsFree(IElement row) => !row.QuerySelector(".nomination-request-decline")!.HasAttribute("disabled");

    private static void RegisterRakel(IRenderedComponent<ClubRegistrationsPage> cut)
    {
        cut.Find("#register-lifter-dialog-search").Input("Rak");
        cut.WaitForAssertion(() => cut.FindAll("#register-lifter-dialog .nomination-dialog-result").Count.ShouldBe(1));
        cut.Find("#register-lifter-dialog .nomination-dialog-result").Click();
        cut.WaitForAssertion(() => cut.FindAll("#register-lifter-dialog select").Count.ShouldBe(2));
        cut.Find("#register-lifter-dialog select[id$=weight]").Change("3");
        cut.Find("#register-lifter-dialog form").Submit();
        cut.WaitForAssertion(() => cut.FindAll("#register-lifter-dialog select").ShouldBeEmpty());
    }

    // Approves both requests, the second while the first one's reload is still on its way; both reloads are held.
    private void ApproveBothWithReloadsHeld(IRenderedComponent<ClubRegistrationsPage> cut)
    {
        cut.WaitForAssertion(() => cut.FindAll(".nomination-request").Count.ShouldBe(2));
        _handler!.HoldLoads = true;
        cut.FindAll(".nomination-request-approve")[0].Click();
        Eventually.Assert(() => _handler.HeldLoads.ShouldBe(1));
        cut.FindAll(".nomination-request-approve")[1].Click();
        Eventually.Assert(() => _handler.HeldLoads.ShouldBe(2));
    }

    private IRenderedComponent<ClubRegistrationsPage> OpenChangeDialog(AdminRegisteredLifter lifter)
    {
        Register(Page(registered: [lifter]));
        IRenderedComponent<ClubRegistrationsPage> cut = Render();
        cut.WaitForAssertion(() => cut.FindAll(".all-registered-lifter").Count.ShouldBe(1));
        cut.Find(".all-registered-change").Click();
        return cut;
    }

    private IRenderedComponent<ClubRegistrationsPage> Render() =>
        _context.Render<ClubRegistrationsPage>(parameters => parameters.Add(p => p.Slug, MeetSlug));

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void Register(AllMeetNominations page, CurrentUserClub? administeredClub = null)
    {
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        _handler = new AdminHandler(page, administeredClub);
        _context.Services.AddSingleton(new HttpClient(_handler) { BaseAddress = new Uri("http://localhost") });
        _context.Services.AddScoped<MyAthleteState>();
        _context.Services.AddSingleton<TimeProvider>(new ManualTimeProvider());
        _context.Services.AddScoped<WaitingRequestsState>();
        _context.AddAuthorization().SetAuthorized("kraft").SetRoles("Admin");
    }

    private sealed class AdminHandler(AllMeetNominations page, CurrentUserClub? administeredClub) : HttpMessageHandler
    {
        private readonly List<string> _sent = [];
        private readonly List<string> _requested = [];
        private readonly List<TaskCompletionSource<AllMeetNominations?>> _heldLoads = [];

        internal NominationCandidateCheck? CheckAnswer { get; set; }

        // Holds each reload of the page until a test answers it, so reloads can arrive out of order.
        internal bool HoldLoads { get; set; }

        internal TaskCompletionSource? HoldChanges { get; set; }

        internal int HeldLoads
        {
            get
            {
                lock (_sent)
                {
                    return _heldLoads.Count;
                }
            }
        }

        // What the API answers next; a change made elsewhere shows in the waiting-requests revision too.
        internal AllMeetNominations Answer { get; set; } = page;

        internal IReadOnlyList<string> Sent
        {
            get
            {
                lock (_sent)
                {
                    return [.. _sent];
                }
            }
        }

        internal IReadOnlyList<string> Requested
        {
            get
            {
                lock (_sent)
                {
                    return [.. _requested];
                }
            }
        }

        internal void AnswerLoad(int index, AllMeetNominations page) => HeldLoad(index).SetResult(page);

        // A held reload answered with null fails.
        internal void FailLoad(int index) => HeldLoad(index).SetResult(null);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string path = request.RequestUri!.PathAndQuery;

            // The meet bar's answer: an admin's links. It is kept out of Requested, which lists the page's own reads.
            if (request.Method == HttpMethod.Get && path.EndsWith("/management", StringComparison.Ordinal))
            {
                return Ok(new Contracts.Meets.MeetManagement(true, true, true, [], true, true));
            }

            if (request.Method == HttpMethod.Get)
            {
                TaskCompletionSource<AllMeetNominations?>? held = null;

                lock (_sent)
                {
                    _requested.Add(path);

                    if (HoldLoads && path == $"/meets/{MeetSlug}/nominations/all")
                    {
                        held = new TaskCompletionSource<AllMeetNominations?>(TaskCreationOptions.RunContinuationsAsynchronously);
                        _heldLoads.Add(held);
                    }
                }

                if (held is not null)
                {
                    return await held.Task is AllMeetNominations heldPage ? Ok(heldPage) : new HttpResponseMessage(HttpStatusCode.InternalServerError);
                }

                if (path == "/users/me")
                {
                    return Ok(new CurrentUser(null, administeredClub, null));
                }

                if (path == "/users/me/waiting-requests")
                {
                    string revision = string.Join(',', Answer.Requests.Select(r => r.NominationId));
                    return Ok(new WaitingRequestCounts(null, new WaitingRequestCount(0, null), revision, []));
                }

                if (path.StartsWith("/athletes?", StringComparison.Ordinal))
                {
                    return Ok(new List<AthleteSummary> { new("rakel", "Rakel Óladóttir", 2000, "f", ["open"], 3, "Massi", true) });
                }

                return path.Contains("/nominations/check", StringComparison.Ordinal) ? Ok(CheckAnswer) : Ok(Answer);
            }

            string body = request.Content is null ? string.Empty : " " + await request.Content.ReadAsStringAsync(cancellationToken);

            lock (_sent)
            {
                _sent.Add($"{request.Method} {path}{body}");
            }

            if (request.Method == HttpMethod.Put && HoldChanges is not null)
            {
                await HoldChanges.Task;
            }

            if (request.Method == HttpMethod.Put && path.EndsWith("/kennitala", StringComparison.Ordinal))
            {
                return Ok(new AthleteKennitala("080808-2390"));
            }

            return path.EndsWith("/removal", StringComparison.Ordinal)
                ? new HttpResponseMessage(HttpStatusCode.NoContent)
                : new HttpResponseMessage(HttpStatusCode.Created) { Content = JsonContent.Create(new CreatedNomination(9)) };
        }

        private static HttpResponseMessage Ok<T>(T value) =>
            new(HttpStatusCode.OK) { Content = JsonContent.Create(value) };

        private TaskCompletionSource<AllMeetNominations?> HeldLoad(int index)
        {
            lock (_sent)
            {
                return _heldLoads[index];
            }
        }
    }
}
