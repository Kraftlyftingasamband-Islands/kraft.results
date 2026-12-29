using System.Net;
using System.Net.Http.Json;

using AngleSharp.Dom;

using Bunit;
using Bunit.TestDoubles;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Claims;
using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.Contracts.Users;
using KRAFT.Results.Web.Client.Features.Claims;
using KRAFT.Results.Web.Client.Features.Users.MyAthlete;
using KRAFT.Results.Web.Client.Features.Users.WaitingRequests;

using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Claims;

public sealed class ClaimsPageTests : IDisposable
{
    private static readonly DateTime RequestedOn = new(2027, 1, 5, 12, 0, 0, DateTimeKind.Utc);

    private readonly BunitContext _context = new();
    private ClaimsHandler? _handler;

    [Fact]
    public void ListsWaitingClaimWithUserAndAthleteDetails()
    {
        // Arrange
        Register(waiting: [Waiting(1, "Páll Þórsson", "pall@example.com", 1988, "Ármann", claimants: 1)]);

        // Act
        IRenderedComponent<ClaimsPage> cut = _context.Render<ClaimsPage>();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".waiting-claim").Count.ShouldBe(1));
        cut.Find(".waiting-claim .claim-row-title").TextContent.ShouldBe("Sigríður Jónsdóttir");
        cut.Find(".waiting-claim .claim-row-meta").TextContent.Trim().ShouldBe(
            "Tenging við keppanda · Notandi: Páll Þórsson, pall@example.com · Keppandi: f. 1988, Ármann · Send 05.01.2027");
        cut.FindAll(".waiting-claim button").Select(b => b.TextContent).ShouldBe(["Samþykkja", "Hafna"]);
        cut.FindAll(".waiting-claim .claim-pill").ShouldBeEmpty();
    }

    [Fact]
    public void ListsMeetRequestsWaitingOnKraft_AboveTheClaims_EachUnderItsOwnSubheading()
    {
        // Arrange
        Register(
            waiting: [Waiting(1, "Páll Þórsson", "pall@example.com", 1988, "Ármann", claimants: 1)],
            meetRequests: [MeetRequest(5, "Ármann")]);

        // Act
        IRenderedComponent<ClaimsPage> cut = _context.Render<ClaimsPage>();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".nomination-request"));
        cut.FindAll("h3").Select(h => h.TextContent).ShouldBe(["Skráning á mót", "Tenging við keppanda"]);
        cut.Find(".nomination-request .claim-row-title").TextContent.ShouldBe("Tinna Þórsdóttir");
        cut.Find(".nomination-request .claim-row-meta").TextContent
            .ShouldBe("1996 · Ármann · Íslandsmeistaramót í bekkpressu, 27.02.2027 · Svara í síðasta lagi 06.02.2027");
        IElement age = cut.Find(".nomination-request select[aria-label=Aldursflokkur]");
        age.HasAttribute("disabled").ShouldBeTrue();
        age.QuerySelector("option[selected]")!.TextContent.ShouldBe("Opinn flokkur");
        cut.Find(".nomination-request select[aria-label=Þyngdarflokkur]").GetAttribute("value").ShouldBe("3");
        cut.FindAll(".nomination-request button").Select(b => b.TextContent).ShouldBe(["Samþykkja", "Hafna"]);
        cut.FindAll("a.claim-btn").ShouldBeEmpty();
        cut.Find(".claims-heading .claim-pill").TextContent.ShouldBe("2");
    }

    [Fact]
    public void LeavesOutTheClub_WhenTheLifterHasNone()
    {
        // Arrange
        Register(meetRequests: [MeetRequest(5, club: null)]);

        // Act
        IRenderedComponent<ClaimsPage> cut = _context.Render<ClaimsPage>();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".nomination-request .claim-row-meta").TextContent
            .ShouldBe("1996 · Íslandsmeistaramót í bekkpressu, 27.02.2027 · Svara í síðasta lagi 06.02.2027"));
    }

    [Fact]
    public void ApprovesMeetRequest_AtItsMeet_AndTheRowLeaves()
    {
        // Arrange
        Register(meetRequests: [MeetRequest(5, "Ármann")]);
        IRenderedComponent<ClaimsPage> cut = _context.Render<ClaimsPage>();
        cut.WaitForAssertion(() => cut.Find(".nomination-request"));

        // Act
        cut.Find(".nomination-request-approve").Click();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".nomination-request").ShouldBeEmpty());
        _handler!.Posted.ShouldBe(["/meets/islandsmot-bekkpressa/nominations/5/approval"]);
        cut.FindAll("h3").ShouldBeEmpty();
        cut.Find("#bida-kraft-list .claim-row-title").TextContent.ShouldBe("Engar beiðnir bíða");
    }

    [Fact]
    public void DeclinesMeetRequest_AtItsMeet_AndRefreshesTheMenuCount()
    {
        // Arrange
        Register(meetRequests: [MeetRequest(5, "Ármann")]);
        IRenderedComponent<ClaimsPage> cut = _context.Render<ClaimsPage>();
        cut.WaitForAssertion(() => cut.Find(".nomination-request"));
        cut.Find(".nomination-request-decline").Click();
        int countReads = _handler!.Requested.Count(r => r == "/users/me/waiting-requests");

        // Act
        cut.Find("#decline-nomination-request-dialog form").Submit();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".nomination-request").ShouldBeEmpty());
        _handler.Posted.ShouldBe(["/meets/islandsmot-bekkpressa/nominations/5/decline"]);
        cut.WaitForAssertion(() => _handler.Requested.Count(r => r == "/users/me/waiting-requests").ShouldBeGreaterThan(countReads));
    }

    [Fact]
    public void SaysWhy_WhenMeetRequestApprovalIsRefused()
    {
        // Arrange
        Register(meetRequests: [MeetRequest(5, "Ármann")], answerStatus: HttpStatusCode.Conflict, answerErrorCode: ErrorCodes.NominationsRegistrationClosed);
        IRenderedComponent<ClaimsPage> cut = _context.Render<ClaimsPage>();
        cut.WaitForAssertion(() => cut.Find(".nomination-request"));

        // Act
        cut.Find(".nomination-request-approve").Click();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".claims-message[role=alert]").TextContent.ShouldBe(
            "Tinna Þórsdóttir: Skráningu er lokið, svo aðeins KRAFT getur skráð keppandann aftur."));
    }

    [Fact]
    public void KeepsRefusalMessage_WhenRefusedMeetRequestLeavesTheList()
    {
        // Arrange
        Register(
            meetRequests: [MeetRequest(5, "Ármann")],
            answerStatus: HttpStatusCode.Conflict,
            answerErrorCode: ErrorCodes.NominationsRequestNotWaiting,
            refusalAnswersMeetRequest: true);
        IRenderedComponent<ClaimsPage> cut = _context.Render<ClaimsPage>();
        cut.WaitForAssertion(() => cut.Find(".nomination-request"));

        // Act
        cut.Find(".nomination-request-approve").Click();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".nomination-request").ShouldBeEmpty());
        cut.Find(".claims-message[role=alert]").TextContent.ShouldBe(
            "Tinna Þórsdóttir: Beiðninni hefur þegar verið svarað. Listinn hefur verið uppfærður.");
        cut.Find("#bida-kraft-list").TextContent.ShouldContain("Engar beiðnir bíða");
    }

    [Fact]
    public void SplitsWaitingClaimsIntoThoseWaitingOnKraftAndThoseWaitingOnClub()
    {
        // Arrange
        Register(waiting:
        [
            Waiting(1, "Páll Þórsson", "pall@example.com", 1988, "Ármann", claimants: 1, waitsOnClub: false),
            Waiting(2, "Guðrún Helgadóttir", "gudrun@example.com", 2006, "Stjarnan", claimants: 1, waitsOnClub: true),
            Waiting(3, "Gunna", "gunna@example.com", 2007, "Stjarnan", claimants: 1, waitsOnClub: true),
        ]);

        // Act
        IRenderedComponent<ClaimsPage> cut = _context.Render<ClaimsPage>();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".waiting-claim").Count.ShouldBe(3));
        cut.FindAll(".claims-heading h2").Select(h => h.TextContent).ShouldBe(["Bíða svars frá KRAFT", "Bíða svars frá félagi", "Afgreiddar"]);
        cut.FindAll(".claims-heading .claim-pill").Select(p => p.TextContent).ShouldBe(["1", "2"]);
        cut.Find(".claims-hint").TextContent.ShouldBe("Félagið hefur engan stjórnanda, eða keppandinn er ekki í félagi.");
        cut.FindAll("#bida-kraft-list .waiting-claim .claim-row-meta").Single().TextContent.ShouldContain("Páll Þórsson");
        cut.FindAll("#bida-felag-list .waiting-claim").Count.ShouldBe(2);
        cut.FindAll("#bida-felag-list .waiting-claim button").Select(b => b.TextContent).Distinct().ShouldBe(["Samþykkja", "Hafna"]);
    }

    [Fact]
    public async Task GreysAClaimThatMovesToTheClubs_AndAddsItThere()
    {
        // Arrange
        List<WaitingAthleteClaim> waiting =
        [
            Waiting(1, "Páll Þórsson", "pall@example.com", 1988, "Ármann", claimants: 1),
            Waiting(2, "Guðrún Helgadóttir", "gudrun@example.com", 2006, "Stjarnan", claimants: 1, waitsOnClub: true),
        ];
        Register(waiting: waiting);
        IRenderedComponent<ClaimsPage> cut = await RenderLiveAsync();

        // Act
        waiting[0] = waiting[0] with { WaitsOnClub = true };
        await _context.Services.GetRequiredService<WaitingRequestsState>().RefreshAsync();

        // Assert
        await cut.WaitForAssertionAsync(() => cut.FindAll("#bida-felag-list .waiting-claim").Count.ShouldBe(2));
        IElement moved = cut.Find("#bida-kraft-list .waiting-claim");
        moved.ClassList.ShouldContain("claim-row--answered");
        moved.QuerySelector(".claim-row-meta .claim-pill")!.TextContent.ShouldBe("Þegar svarað");
        moved.QuerySelectorAll("button").ShouldBeEmpty();
        IReadOnlyList<IElement> club = cut.FindAll("#bida-felag-list .waiting-claim");
        club[0].ClassList.ShouldNotContain("claim-row--new");
        club[1].ClassList.ShouldContain("claim-row--new");
        club[1].QuerySelector(".claim-row-meta")!.TextContent.ShouldContain("Páll Þórsson");
        cut.FindAll(".claims-heading .claim-pill").Select(p => p.TextContent).ShouldBe(["2"]);
    }

    [Fact]
    public async Task AddsAMeetRequestArrivingElsewhere_AndGreysOneAnsweredElsewhere()
    {
        // Arrange
        List<WaitingNominationRequest> meetRequests = [MeetRequest(10, "Ármann")];
        Register(meetRequests: meetRequests);
        IRenderedComponent<ClaimsPage> cut = await RenderLiveAsync();

        // Act
        meetRequests[0] = MeetRequest(11, "Ármann") with { AthleteName = "Arna Kristjánsdóttir" };
        await _context.Services.GetRequiredService<WaitingRequestsState>().RefreshAsync();

        // Assert
        await cut.WaitForAssertionAsync(() => cut.FindAll(".nomination-request").Count.ShouldBe(2));
        IReadOnlyList<IElement> rows = cut.FindAll(".nomination-request");
        rows[0].ClassList.ShouldContain("claim-row--answered");
        rows[0].QuerySelectorAll("select, button").ShouldBeEmpty();
        rows[1].ClassList.ShouldContain("claim-row--new");
        rows[1].QuerySelector(".claim-row-title")!.TextContent.ShouldBe("Arna Kristjánsdóttir");
        cut.Find("#bida-kraft + .claim-pill").TextContent.ShouldBe("1");
    }

    [Fact]
    public void LeavesOutMissingBirthYearAndClub()
    {
        // Arrange
        Register(waiting: [Waiting(1, "Páll Þórsson", "pall@example.com", null, null, claimants: 1)]);

        // Act
        IRenderedComponent<ClaimsPage> cut = _context.Render<ClaimsPage>();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".waiting-claim .claim-row-meta").TextContent.Trim().ShouldBe(
            "Tenging við keppanda · Notandi: Páll Þórsson, pall@example.com · Send 05.01.2027"));
    }

    [Fact]
    public void SaysHowManyWantTheSameAthlete()
    {
        // Arrange
        Register(waiting:
        [
            Waiting(1, "Guðrún Helgadóttir", "gudrun@example.com", 2006, "Stjarnan", claimants: 2),
            Waiting(2, "Gunna", "gunna@example.com", 2006, "Stjarnan", claimants: 2),
        ]);

        // Act
        IRenderedComponent<ClaimsPage> cut = _context.Render<ClaimsPage>();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".waiting-claim .claim-pill").Count.ShouldBe(2));
        cut.FindAll(".waiting-claim .claim-pill").Select(p => p.TextContent).ShouldAllBe(t => t == "2 vilja þennan keppanda");
        cut.Find(".claims-heading .claim-pill--count").TextContent.ShouldBe("2");
    }

    [Fact]
    public void ShowsEmptyState_WhenNothingWaits()
    {
        // Arrange
        Register();

        // Act
        IRenderedComponent<ClaimsPage> cut = _context.Render<ClaimsPage>();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".claim-card .claim-row-title").TextContent.ShouldBe("Engar beiðnir bíða"));
    }

    [Fact]
    public void ApprovesClaimAndReloads()
    {
        // Arrange
        Register(waiting: [Waiting(7, "Páll Þórsson", "pall@example.com", 1988, "Ármann", claimants: 1)]);
        IRenderedComponent<ClaimsPage> cut = _context.Render<ClaimsPage>();
        cut.WaitForAssertion(() => cut.FindAll(".waiting-claim").Count.ShouldBe(1));

        // Act
        cut.Find(".waiting-claim .claim-btn--primary").Click();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".waiting-claim").ShouldBeEmpty());
        _handler!.Posted.ShouldBe(["/claims/7/approve"]);
        _context.JSInterop.Invocations["Kraftresults.showDialog"].ShouldBeEmpty();
    }

    [Fact]
    public void MarksClaimFromSelfRegisteredAccount()
    {
        // Arrange
        Register(waiting: [Waiting(1, "Páll Þórsson", "pall@example.com", 1988, "Ármann", claimants: 1, selfRegistered: true)]);

        // Act
        IRenderedComponent<ClaimsPage> cut = _context.Render<ClaimsPage>();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".waiting-claim").Count.ShouldBe(1));
        cut.FindAll(".waiting-claim .claim-pill").Select(p => p.TextContent).ShouldBe(["Óstaðfest netfang"]);
    }

    [Fact]
    public void ShowsUnverifiedMarkAfterClaimantCount_WhenBothApply()
    {
        // Arrange
        Register(waiting: [Waiting(1, "Gunna", "gunna@example.com", 2006, "Stjarnan", claimants: 2, waitsOnClub: true, selfRegistered: true)]);

        // Act
        IRenderedComponent<ClaimsPage> cut = _context.Render<ClaimsPage>();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".waiting-claim").Count.ShouldBe(1));
        cut.FindAll(".waiting-claim .claim-pill").Select(p => p.TextContent).ShouldBe(["2 vilja þennan keppanda", "Óstaðfest netfang"]);
    }

    [Fact]
    public async Task DropsUnverifiedMark_WhenClaimIsAnsweredElsewhere()
    {
        // Arrange
        List<WaitingAthleteClaim> waiting = [Waiting(1, "Páll Þórsson", "pall@example.com", 1988, "Ármann", claimants: 1, selfRegistered: true)];
        Register(waiting: waiting);
        IRenderedComponent<ClaimsPage> cut = await RenderLiveAsync();

        // Act
        waiting.Clear();
        await _context.Services.GetRequiredService<WaitingRequestsState>().RefreshAsync();

        // Assert
        await cut.WaitForAssertionAsync(() => cut.Find(".waiting-claim").ClassList.ShouldContain("claim-row--answered"));
        cut.FindAll(".waiting-claim .claim-pill").Select(p => p.TextContent).ShouldBe(["Þegar svarað"]);
    }

    [Fact]
    public void AsksBeforeApprovingClaimFromSelfRegisteredAccount()
    {
        // Arrange
        Register(waiting: [Waiting(7, "Páll Þórsson", "pall@example.com", 1988, "Ármann", claimants: 1, selfRegistered: true)]);
        IRenderedComponent<ClaimsPage> cut = _context.Render<ClaimsPage>();
        cut.WaitForAssertion(() => cut.FindAll(".waiting-claim").Count.ShouldBe(1));

        // Act
        cut.Find(".waiting-claim .claim-btn--primary").Click();

        // Assert
        _handler!.Posted.ShouldBeEmpty();
        _context.JSInterop.Invocations["Kraftresults.showDialog"].Select(i => i.Arguments[0]).ShouldBe(["approve-claim-dialog"]);
        cut.Find("#approve-claim-dialog .confirm-dialog-title").TextContent.ShouldBe("Samþykkja tengingu");
        cut.Find("#approve-claim-dialog .confirm-dialog-message").TextContent.ShouldBe(
            "Páll Þórsson stofnaði aðganginn án þess að netfangið væri staðfest. Hafðu samband við keppandann, til dæmis í síma, og fáðu staðfest að þetta sé rétt manneskja. Notandinn sér kennitölu keppandans.");
        IElement confirm = cut.Find("#approve-claim-dialog .btn-confirm");
        confirm.TextContent.Trim().ShouldBe("Samþykkja");
        confirm.ClassList.ShouldContain("btn-confirm--primary");
    }

    [Fact]
    public void ApprovesClaimFromSelfRegisteredAccount_OnceConfirmed()
    {
        // Arrange
        Register(waiting: [Waiting(7, "Páll Þórsson", "pall@example.com", 1988, "Ármann", claimants: 1, selfRegistered: true)]);
        IRenderedComponent<ClaimsPage> cut = _context.Render<ClaimsPage>();
        cut.WaitForAssertion(() => cut.FindAll(".waiting-claim").Count.ShouldBe(1));
        cut.Find(".waiting-claim .claim-btn--primary").Click();

        // Act
        cut.Find("#approve-claim-dialog .btn-confirm").Click();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".waiting-claim").ShouldBeEmpty());
        _handler!.Posted.ShouldBe(["/claims/7/approve"]);
        _context.JSInterop.Invocations["Kraftresults.closeDialog"].Select(i => i.Arguments[0]).ShouldContain("approve-claim-dialog");
    }

    [Fact]
    public void LeavesClaimFromSelfRegisteredAccountWaiting_WhenApprovalIsCancelled()
    {
        // Arrange
        Register(waiting: [Waiting(7, "Páll Þórsson", "pall@example.com", 1988, "Ármann", claimants: 1, selfRegistered: true)]);
        IRenderedComponent<ClaimsPage> cut = _context.Render<ClaimsPage>();
        cut.WaitForAssertion(() => cut.FindAll(".waiting-claim").Count.ShouldBe(1));
        cut.Find(".waiting-claim .claim-btn--primary").Click();

        // Act
        cut.Find("#approve-claim-dialog .btn-cancel").Click();

        // Assert
        _handler!.Posted.ShouldBeEmpty();
        cut.FindAll(".waiting-claim").Count.ShouldBe(1);
        _context.JSInterop.Invocations["Kraftresults.closeDialog"].Select(i => i.Arguments[0]).ShouldBe(["approve-claim-dialog"]);
    }

    [Fact]
    public void RefreshesTheMenuCount_AfterAnAnswer()
    {
        // Arrange
        Register(waiting: [Waiting(7, "Páll Þórsson", "pall@example.com", 1988, "Ármann", claimants: 1)]);
        IRenderedComponent<ClaimsPage> cut = _context.Render<ClaimsPage>();
        cut.WaitForAssertion(() => cut.FindAll(".waiting-claim").Count.ShouldBe(1));
        WaitingRequestsState state = _context.Services.GetRequiredService<WaitingRequestsState>();
        _ = state.EnsureLoadedAsync();
        cut.WaitForAssertion(() => state.Count(WaitingRequestKind.Kraft).ShouldBe(1));

        // Act
        cut.Find(".waiting-claim .claim-btn--primary").Click();

        // Assert
        cut.WaitForAssertion(() => state.Count(WaitingRequestKind.Kraft).ShouldBe(0));
    }

    [Fact]
    public void ReloadsAndSaysSo_WhenClaimWasAlreadyAnswered()
    {
        // Arrange
        Register(waiting: [Waiting(7, "Páll Þórsson", "pall@example.com", 1988, "Ármann", claimants: 1)], answerStatus: HttpStatusCode.Conflict);
        IRenderedComponent<ClaimsPage> cut = _context.Render<ClaimsPage>();
        cut.WaitForAssertion(() => cut.FindAll(".waiting-claim").Count.ShouldBe(1));

        // Act
        cut.FindAll(".waiting-claim button")[1].Click();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".claims-message").TextContent.ShouldBe("Beiðninni hefur þegar verið svarað. Listinn hefur verið uppfærður."));
        cut.FindAll(".waiting-claim").ShouldBeEmpty();
        _handler!.Posted.ShouldBe(["/claims/7/reject"]);
    }

    [Fact]
    public void KeepsClaimWaitingAndSaysWhy_WhenUserIsAdminOfAnotherClub()
    {
        // Arrange
        Register(
            waiting: [Waiting(7, "Páll Þórsson", "pall@example.com", 1988, "Ármann", claimants: 1)],
            answerStatus: HttpStatusCode.Conflict,
            answerErrorCode: ErrorCodes.AthleteClaimsClubAdminOfOtherClub);
        IRenderedComponent<ClaimsPage> cut = _context.Render<ClaimsPage>();
        cut.WaitForAssertion(() => cut.FindAll(".waiting-claim").Count.ShouldBe(1));

        // Act
        cut.Find(".waiting-claim .claim-btn--primary").Click();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".claims-message").TextContent
            .ShouldBe("Notandinn er stjórnandi annars félags en keppandinn er í. Taka þarf það hlutverk af áður en beiðnin er samþykkt."));
        cut.FindAll(".waiting-claim").Count.ShouldBe(1);
        _handler!.Posted.ShouldBe(["/claims/7/approve"]);
    }

    [Fact]
    public void ListsAnsweredClaimsWithTheirOutcome()
    {
        // Arrange
        Register(answered:
        [
            Answered(1, AnsweredAthleteClaimOutcome.Approved),
            Answered(2, AnsweredAthleteClaimOutcome.Rejected),
            Answered(3, AnsweredAthleteClaimOutcome.Undone),
        ]);

        // Act
        IRenderedComponent<ClaimsPage> cut = _context.Render<ClaimsPage>();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".answered-claim").Count.ShouldBe(3));
        IReadOnlyList<AngleSharp.Dom.IElement> rows = cut.FindAll(".answered-claim");
        rows[0].QuerySelector(".claim-row-meta")!.TextContent.ShouldBe("Notandi: Katrín Jónsdóttir, katrin@example.com · Samþykkt 02.01.2027 af anna");
        rows[0].QuerySelector("button")!.TextContent.ShouldBe("Rjúfa tengingu");
        rows[1].QuerySelector(".claim-row-meta")!.TextContent.ShouldContain("Hafnað 02.01.2027 af anna");
        rows[1].QuerySelector(".claim-pill")!.TextContent.ShouldBe("Hafnað");
        rows[2].QuerySelector(".claim-pill")!.TextContent.ShouldBe("Tenging rofin");
        rows[2].QuerySelector("button").ShouldBeNull();
    }

    [Fact]
    public void UndoesLinkOnlyAfterConfirming()
    {
        // Arrange
        Register(answered: [Answered(4, AnsweredAthleteClaimOutcome.Approved)]);
        IRenderedComponent<ClaimsPage> cut = _context.Render<ClaimsPage>();
        cut.WaitForAssertion(() => cut.FindAll(".answered-claim button").Count.ShouldBe(1));
        cut.Find(".answered-claim button").Click();
        _handler!.Posted.ShouldBeEmpty();

        // Act
        cut.Find("#undo-claim-dialog .btn-confirm").Click();

        // Assert
        cut.WaitForAssertion(() => _handler.Posted.ShouldBe(["/claims/4/undo"]));
    }

    [Fact]
    public void LoadsNextPage_WhenShowingMore()
    {
        // Arrange
        Register(answered: [.. Enumerable.Range(1, 25).Select(id => Answered(id, AnsweredAthleteClaimOutcome.Rejected))]);
        IRenderedComponent<ClaimsPage> cut = _context.Render<ClaimsPage>();
        cut.WaitForAssertion(() => cut.FindAll(".answered-claim").Count.ShouldBe(20));

        // Act
        cut.Find(".claims-more button").Click();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".answered-claim").Count.ShouldBe(25));
        cut.FindAll(".claims-more").ShouldBeEmpty();
    }

    [Fact]
    public void ShowsTheNewestReload_WhenAnOlderOneArrivesAfterIt()
    {
        // Arrange
        IRenderedComponent<ClaimsPage> cut = ApproveBothWithReloadsHeld();
        _handler!.AnswerLoad(1, []);
        cut.WaitForAssertion(() => IsFree(cut.FindAll(".nomination-request")[1]).ShouldBeTrue());

        // Act
        _handler.AnswerLoad(0, [Waiting(7, "Páll Þórsson", "pall@example.com", 1988, "Ármann", claimants: 1)]);

        // Assert
        cut.WaitForAssertion(() => IsFree(cut.FindAll(".nomination-request")[0]).ShouldBeTrue());
        cut.FindAll(".waiting-claim").ShouldBeEmpty();
    }

    [Fact]
    public void KeepsTheNewestReload_WhenAnOlderOneFailsAfterIt()
    {
        // Arrange
        IRenderedComponent<ClaimsPage> cut = ApproveBothWithReloadsHeld();
        _handler!.AnswerLoad(1, []);
        cut.WaitForAssertion(() => IsFree(cut.FindAll(".nomination-request")[1]).ShouldBeTrue());

        // Act
        _handler.FailLoad(0);

        // Assert
        cut.WaitForAssertion(() => (cut.FindAll(".error-state").Count > 0 || IsFree(cut.FindAll(".nomination-request")[0])).ShouldBeTrue());
        cut.FindAll(".error-state").ShouldBeEmpty();
        cut.FindAll(".nomination-request").Count.ShouldBe(2);
    }

    public void Dispose()
    {
        _context.Dispose();
        _handler?.Dispose();
    }

    private static bool IsFree(IElement row) => !row.QuerySelector(".nomination-request-decline")!.HasAttribute("disabled");

    private static WaitingAthleteClaim Waiting(int id, string user, string email, int? year, string? club, int claimants, bool waitsOnClub = false, bool selfRegistered = false) =>
        new(id, user, email, "sigridur-jonsdottir", "Sigríður Jónsdóttir", year, club, RequestedOn, claimants, waitsOnClub, selfRegistered);

    private static WaitingNominationRequest MeetRequest(int id, string? club) =>
        new(
            id,
            "islandsmot-bekkpressa",
            "Íslandsmeistaramót í bekkpressu",
            new DateOnly(2027, 2, 27),
            "tinna",
            "Tinna Þórsdóttir",
            "Opinn flokkur",
            "63",
            club,
            new DateOnly(2027, 2, 6),
            1996,
            "open",
            3,
            [new NominationAgeCategoryOption("open", "Opinn flokkur", [new(3, "63"), new(4, "69")])]);

    private static AnsweredAthleteClaim Answered(int id, AnsweredAthleteClaimOutcome outcome) =>
        new(
            id,
            "Katrín Jónsdóttir",
            "katrin@example.com",
            "katrin-jonsdottir",
            "Katrín Jónsdóttir",
            outcome,
            new DateTime(2027, 1, 2, 12, 0, 0, DateTimeKind.Utc),
            "anna");

    // The page as opened, after the menu has read what waits once.
    private async Task<IRenderedComponent<ClaimsPage>> RenderLiveAsync()
    {
        await _context.Services.GetRequiredService<WaitingRequestsState>().RefreshAsync();
        IRenderedComponent<ClaimsPage> cut = _context.Render<ClaimsPage>();
        await cut.WaitForAssertionAsync(() => cut.Find("#afgreiddar"));
        return cut;
    }

    // Two meet requests whose approvals are refused, the second approved while the first one's reload is still on its
    // way; both reloads are held.
    private IRenderedComponent<ClaimsPage> ApproveBothWithReloadsHeld()
    {
        Register(meetRequests: [MeetRequest(5, "Ármann"), MeetRequest(6, "Ármann")], answerStatus: HttpStatusCode.Conflict, answerErrorCode: ErrorCodes.NominationsAthleteBanned);
        IRenderedComponent<ClaimsPage> cut = _context.Render<ClaimsPage>();
        cut.WaitForAssertion(() => cut.FindAll(".nomination-request").Count.ShouldBe(2));
        _handler!.HoldLoads = true;
        cut.FindAll(".nomination-request-approve")[0].Click();
        Eventually.Assert(() => _handler.HeldLoads.ShouldBe(1));
        cut.FindAll(".nomination-request-approve")[1].Click();
        Eventually.Assert(() => _handler.HeldLoads.ShouldBe(2));
        return cut;
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void Register(
        List<WaitingAthleteClaim>? waiting = null,
        List<AnsweredAthleteClaim>? answered = null,
        HttpStatusCode answerStatus = HttpStatusCode.NoContent,
        string? answerErrorCode = null,
        List<WaitingNominationRequest>? meetRequests = null,
        bool refusalAnswersMeetRequest = false)
    {
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        _handler = new ClaimsHandler(waiting ?? [], answered ?? [], answerStatus, answerErrorCode, meetRequests ?? [], refusalAnswersMeetRequest);
        _context.Services.AddSingleton(new HttpClient(_handler) { BaseAddress = new Uri("http://localhost") });
        _context.Services.AddScoped<MyAthleteState>();
        _context.Services.AddSingleton<TimeProvider>(new ManualTimeProvider());
        _context.Services.AddScoped<WaitingRequestsState>();
        _context.AddAuthorization().SetAuthorized("admin").SetRoles("Admin");
    }

    // Answering a claim takes it off the waiting list, as the API does, unless the API refuses it with an
    // error code that leaves the claim waiting. A request refused because it was answered or lapsed elsewhere
    // leaves the waiting list as well.
    private sealed class ClaimsHandler(
        List<WaitingAthleteClaim> waiting,
        List<AnsweredAthleteClaim> answered,
        HttpStatusCode answerStatus,
        string? answerErrorCode,
        List<WaitingNominationRequest> meetRequests,
        bool refusalAnswersMeetRequest)
        : HttpMessageHandler
    {
        private const int PageSize = 20;
        private readonly List<string> _posted = [];
        private readonly List<string> _requested = [];
        private readonly List<TaskCompletionSource<List<WaitingAthleteClaim>?>> _heldLoads = [];

        // Holds each read of the waiting claims until a test answers it, so reloads can arrive out of order.
        internal bool HoldLoads { get; set; }

        internal int HeldLoads
        {
            get
            {
                lock (_posted)
                {
                    return _heldLoads.Count;
                }
            }
        }

        internal IReadOnlyList<string> Requested
        {
            get
            {
                lock (_posted)
                {
                    return [.. _requested];
                }
            }
        }

        internal IReadOnlyList<string> Posted
        {
            get
            {
                lock (_posted)
                {
                    return [.. _posted];
                }
            }
        }

        internal void AnswerLoad(int index, List<WaitingAthleteClaim> claims) => HeldLoad(index).SetResult(claims);

        // A held read answered with null fails.
        internal void FailLoad(int index) => HeldLoad(index).SetResult(null);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string path = request.RequestUri!.AbsolutePath;

            if (request.Method == HttpMethod.Get && HoldLoads && path == "/claims/waiting")
            {
                TaskCompletionSource<List<WaitingAthleteClaim>?> held = new(TaskCreationOptions.RunContinuationsAsynchronously);

                lock (_posted)
                {
                    _requested.Add(path);
                    _heldLoads.Add(held);
                }

                return AnswerHeldAsync(held.Task);
            }

            if (request.Method == HttpMethod.Post)
            {
                lock (_posted)
                {
                    _posted.Add(path);
                }

                if (answerErrorCode is not null)
                {
                    if (refusalAnswersMeetRequest)
                    {
                        meetRequests.Clear();
                    }

                    return Task.FromResult(new HttpResponseMessage(answerStatus)
                    {
                        Content = JsonContent.Create(new ErrorResponse(answerErrorCode, "error")),
                    });
                }

                if (path.StartsWith("/meets/", StringComparison.Ordinal))
                {
                    meetRequests.Clear();
                    return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NoContent));
                }

                waiting.Clear();
                return Task.FromResult(new HttpResponseMessage(answerStatus));
            }

            lock (_posted)
            {
                _requested.Add(path);
            }

            if (path == "/users/me")
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new CurrentUser(null, null, null)) });
            }

            if (path == "/users/me/waiting-requests")
            {
                WaitingRequestCount kraft = new(waiting.Count(c => !c.WaitsOnClub) + meetRequests.Count, null);
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new WaitingRequestCounts(null, kraft, Revision(), [])) });
            }

            if (path == "/nomination-requests/waiting-on-kraft")
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(meetRequests) });
            }

            if (path == "/claims/waiting")
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(waiting) });
            }

            int page = int.Parse(request.RequestUri.Query.Split('=')[1], System.Globalization.CultureInfo.InvariantCulture);
            PagedResponse<AnsweredAthleteClaim> body = new(
                [.. answered.Skip((page - 1) * PageSize).Take(PageSize)], page, PageSize, answered.Count);

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(body) });
        }

        private static async Task<HttpResponseMessage> AnswerHeldAsync(Task<List<WaitingAthleteClaim>?> held) =>
            await held is List<WaitingAthleteClaim> claims
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(claims) }
                : new HttpResponseMessage(HttpStatusCode.InternalServerError);

        private TaskCompletionSource<List<WaitingAthleteClaim>?> HeldLoad(int index)
        {
            lock (_posted)
            {
                return _heldLoads[index];
            }
        }

        // Changes with the set of waiting items, as the API's revision does.
        private string Revision() =>
            string.Join(',', waiting.Select(c => $"claim:{c.ClaimId}").Concat(meetRequests.Select(r => $"request:{r.NominationId}")));
    }
}
