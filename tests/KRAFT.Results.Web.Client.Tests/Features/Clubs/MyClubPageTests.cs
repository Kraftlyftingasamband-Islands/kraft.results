using System.Net;
using System.Net.Http.Json;

using AngleSharp.Dom;

using Bunit;
using Bunit.TestDoubles;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Claims;
using KRAFT.Results.Contracts.Clubs;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.Contracts.Users;
using KRAFT.Results.Web.Client.Features.Clubs.MyClub;
using KRAFT.Results.Web.Client.Features.Users.MyAthlete;
using KRAFT.Results.Web.Client.Features.Users.WaitingRequests;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Clubs;

public sealed class MyClubPageTests : IDisposable
{
    private const string WaitingRequestsPath = "/users/me/waiting-requests";

    private static readonly CurrentUserClub Stjarnan = new("stjarnan", "Stjarnan");
    private static readonly DateTime AppointedOn = new(2027, 1, 4, 12, 0, 0, DateTimeKind.Utc);

    private readonly BunitContext _context = new();
    private MyClubHandler? _handler;

    [Fact]
    public void SaysPageIsOnlyForClubAdmins_WhenUserAdministersNoClub()
    {
        // Arrange
        Register(administeredClub: null, Panel());

        // Act
        IRenderedComponent<MyClubPage> cut = _context.Render<MyClubPage>();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".my-club-only").TextContent.ShouldBe("Þessi síða er aðeins fyrir stjórnendur félaga."));
        _handler!.Requested.ShouldNotContain("/teams/stjarnan/admin-panel");
    }

    [Fact]
    public void StartsWithRequestsFromLifters_WithTheLiftersChoicePreselected()
    {
        // Arrange
        Register(Stjarnan, Panel(
            upcoming: [Upcoming("islandsmot-unglinga", "Íslandsmeistaramót unglinga", new DateOnly(2027, 2, 6), NominationWindow.Open, 3, waitingRequests: 1)],
            requests: [Request(5, twoAgeCategories: true)]));

        // Act
        IRenderedComponent<MyClubPage> cut = _context.Render<MyClubPage>();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".nomination-request"));
        cut.FindAll("h2")[0].TextContent.ShouldBe("Beiðnir frá keppendum");
        cut.Find("h2#beidnir-keppendur + .claim-pill--count").TextContent.ShouldBe("1");
        cut.Find(".nomination-request .claim-row-title").TextContent.ShouldBe("Guðrún Helgadóttir");
        cut.Find(".nomination-request .claim-row-meta").TextContent.ShouldBe(
            "2006 · Íslandsmeistaramót unglinga, 06.02.2027 · Svara í síðasta lagi 16.01.2027");
        cut.Find(".nomination-request select[aria-label=Aldursflokkur]").GetAttribute("value").ShouldBe("junior");
        cut.Find(".nomination-request select[aria-label=Þyngdarflokkur]").GetAttribute("value").ShouldBe("4");
        cut.FindAll(".nomination-request button").Select(b => b.TextContent).ShouldBe(["Samþykkja", "Hafna"]);
    }

    [Fact]
    public void DisablesTheOnlyAgeCategory()
    {
        // Arrange
        Register(Stjarnan, Panel(requests: [Request(5, twoAgeCategories: false)]));

        // Act
        IRenderedComponent<MyClubPage> cut = _context.Render<MyClubPage>();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".nomination-request"));
        IElement age = cut.Find(".nomination-request select[aria-label=Aldursflokkur]");
        age.HasAttribute("disabled").ShouldBeTrue();
        age.ClassList.ShouldContain("select-locked");
        age.QuerySelectorAll("option").Select(o => o.TextContent).ShouldBe(["Unglingaflokkur"]);
    }

    [Fact]
    public void ShowsNoRequestSection_WithoutRequests()
    {
        // Arrange
        Register(Stjarnan, Panel());

        // Act
        IRenderedComponent<MyClubPage> cut = _context.Render<MyClubPage>();

        // Assert
        cut.WaitForAssertion(() => cut.Find("h2#beidnir"));
        cut.FindAll("h2#beidnir-keppendur").ShouldBeEmpty();
        cut.FindAll(".nomination-request").ShouldBeEmpty();
    }

    [Fact]
    public void ApprovesRequest_AtItsMeet_AndTheRowLeaves()
    {
        // Arrange
        Register(Stjarnan, Panel(requests: [Request(5, twoAgeCategories: true)]));
        IRenderedComponent<MyClubPage> cut = _context.Render<MyClubPage>();
        cut.WaitForAssertion(() => cut.Find(".nomination-request"));
        cut.Find(".nomination-request select[aria-label=Þyngdarflokkur]").Change("3");

        // Act
        cut.Find(".nomination-request-approve").Click();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".nomination-request").ShouldBeEmpty());
        _handler!.Sent.ShouldBe(["POST /meets/islandsmot-unglinga/nominations/5/approval {\"ageCategorySlug\":\"junior\",\"weightCategoryId\":3,\"requestedAgeCategorySlug\":\"junior\",\"requestedWeightCategoryId\":4}"]);
        cut.WaitForAssertion(() => _handler.Requested.ShouldContain(WaitingRequestsPath));
    }

    [Fact]
    public void DeclinesRequest_AtItsMeet_AndTheRowLeaves()
    {
        // Arrange
        Register(Stjarnan, Panel(requests: [Request(5, twoAgeCategories: true)]));
        IRenderedComponent<MyClubPage> cut = _context.Render<MyClubPage>();
        cut.WaitForAssertion(() => cut.Find(".nomination-request"));
        cut.Find(".nomination-request-decline").Click();

        // Act
        cut.Find("#decline-nomination-request-dialog-reason").Input("Of seint");
        cut.Find("#decline-nomination-request-dialog form").Submit();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".nomination-request").ShouldBeEmpty());
        _handler!.Sent.ShouldBe(["POST /meets/islandsmot-unglinga/nominations/5/decline {\"reason\":\"Of seint\"}"]);
        cut.WaitForAssertion(() => _handler.Requested.ShouldContain(WaitingRequestsPath));
    }

    [Fact]
    public void SaysWhyAndReloads_WhenApprovalIsRefused()
    {
        // Arrange
        Register(Stjarnan, Panel(requests: [Request(5, twoAgeCategories: true)]), requestAnswerError: ErrorCodes.NominationsRequestNotWaiting);
        IRenderedComponent<MyClubPage> cut = _context.Render<MyClubPage>();
        cut.WaitForAssertion(() => cut.Find(".nomination-request"));

        // Act
        cut.Find(".nomination-request-approve").Click();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".claims-message[role=alert]").TextContent.ShouldBe(
            "Guðrún Helgadóttir: Beiðninni hefur þegar verið svarað. Listinn hefur verið uppfærður."));
        _handler!.Requested.Count(r => r == "/teams/stjarnan/admin-panel").ShouldBe(2);
    }

    [Fact]
    public async Task AddsARequestArrivingElsewhere_AtTheBottom_KeepingTheRowsShownAndTheAdminsChoice()
    {
        // Arrange
        Register(Stjarnan, Panel(requests: [Named(5, "Guðrún Helgadóttir")]));
        IRenderedComponent<MyClubPage> cut = await RenderLiveAsync();
        await cut.Find(".nomination-request select[aria-label=Þyngdarflokkur]").ChangeAsync(new ChangeEventArgs { Value = "3" });

        // Act
        await ArriveElsewhereAsync(p => p with { WaitingRequests = [Named(7, "Arna Kristjánsdóttir"), .. p.WaitingRequests] });

        // Assert
        await cut.WaitForAssertionAsync(() => cut.FindAll(".nomination-request .claim-row-title").Select(t => t.TextContent).ShouldBe(["Guðrún Helgadóttir", "Arna Kristjánsdóttir"]));
        cut.FindAll(".nomination-request")[1].ClassList.ShouldContain("claim-row--new");
        cut.FindAll(".nomination-request")[0].ClassList.ShouldNotContain("claim-row--new");
        cut.FindAll(".nomination-request select[aria-label=Þyngdarflokkur]")[0].GetAttribute("value").ShouldBe("3");
        cut.Find("h2#beidnir-keppendur + .claim-pill--count").TextContent.ShouldBe("2");
    }

    [Fact]
    public async Task GreysARequestAnsweredElsewhere_InPlace_WithoutControls()
    {
        // Arrange
        Register(Stjarnan, Panel(requests: [Named(5, "Guðrún Helgadóttir"), Named(6, "Sunna Pálsdóttir"), Named(7, "Arna Kristjánsdóttir")]));
        IRenderedComponent<MyClubPage> cut = await RenderLiveAsync();

        // Act
        await ArriveElsewhereAsync(p => p with { WaitingRequests = [.. p.WaitingRequests.Where(r => r.NominationId != 6)] });

        // Assert
        await cut.WaitForAssertionAsync(() => cut.FindAll(".nomination-request")[1].ClassList.ShouldContain("claim-row--answered"));
        IElement answered = cut.FindAll(".nomination-request")[1];
        answered.QuerySelector(".claim-row-title")!.TextContent.ShouldBe("Sunna Pálsdóttir");
        answered.QuerySelector(".claim-row-meta .claim-pill")!.TextContent.ShouldBe("Þegar svarað");
        answered.QuerySelectorAll("select, button").ShouldBeEmpty();
        cut.FindAll(".nomination-request .claim-row-title").Select(t => t.TextContent).ShouldBe(["Guðrún Helgadóttir", "Sunna Pálsdóttir", "Arna Kristjánsdóttir"]);
        cut.Find("h2#beidnir-keppendur + .claim-pill--count").TextContent.ShouldBe("2");
    }

    [Fact]
    public async Task KeepsTheRequestSection_WhileItHoldsOnlyAnsweredRows()
    {
        // Arrange
        Register(Stjarnan, Panel(requests: [Named(5, "Guðrún Helgadóttir")]));
        IRenderedComponent<MyClubPage> cut = await RenderLiveAsync();

        // Act
        await ArriveElsewhereAsync(p => p with { WaitingRequests = [] });

        // Assert
        await cut.WaitForAssertionAsync(() => cut.Find(".nomination-request").ClassList.ShouldContain("claim-row--answered"));
        cut.FindAll("h2#beidnir-keppendur").Count.ShouldBe(1);
        cut.FindAll("h2#beidnir-keppendur + .claim-pill--count").ShouldBeEmpty();
    }

    [Fact]
    public async Task RemovesTheRowTheAdminAnswers_AndKeepsRowsAnsweredElsewhere()
    {
        // Arrange
        Register(Stjarnan, Panel(requests: [Named(5, "Guðrún Helgadóttir"), Named(6, "Sunna Pálsdóttir")]));
        IRenderedComponent<MyClubPage> cut = await RenderLiveAsync();
        await ArriveElsewhereAsync(p => p with { WaitingRequests = [.. p.WaitingRequests.Where(r => r.NominationId != 6)] });
        await cut.WaitForAssertionAsync(() => cut.FindAll(".claim-row--answered").Count.ShouldBe(1));

        // Act
        await cut.Find(".nomination-request-approve").ClickAsync(new MouseEventArgs());

        // Assert
        await cut.WaitForAssertionAsync(() => cut.FindAll(".nomination-request .claim-row-title").Select(t => t.TextContent).ShouldBe(["Sunna Pálsdóttir"]));
        cut.Find(".nomination-request").ClassList.ShouldContain("claim-row--answered");
    }

    [Fact]
    public async Task GreysAClaimAnsweredElsewhere_AndAddsANewOneAtTheBottom()
    {
        // Arrange
        Register(Stjarnan, Panel(waiting: [Waiting(41)]));
        IRenderedComponent<MyClubPage> cut = await RenderLiveAsync();

        // Act
        await ArriveElsewhereAsync(p => p with { WaitingClaims = [Waiting(42) with { AthleteName = "Arna Kristjánsdóttir" }] });

        // Assert
        await cut.WaitForAssertionAsync(() => cut.FindAll(".my-club-claim").Count.ShouldBe(2));
        IReadOnlyList<IElement> rows = cut.FindAll(".my-club-claim");
        rows[0].ClassList.ShouldContain("claim-row--answered");
        rows[0].QuerySelector(".claim-row-meta .claim-pill")!.TextContent.ShouldBe("Þegar svarað");
        rows[0].QuerySelectorAll("button").ShouldBeEmpty();
        rows[1].ClassList.ShouldContain("claim-row--new");
        rows[1].QuerySelector(".claim-row-title")!.TextContent.ShouldBe("Arna Kristjánsdóttir");
        cut.Find("h2#beidnir + .claim-pill--count").TextContent.ShouldBe("1");
    }

    [Fact]
    public void StartsWithUpcomingMeetsAndTheClubsRegistrations()
    {
        // Arrange
        Register(Stjarnan, Panel(upcoming:
        [
            Upcoming("byrjendamot", "Byrjendamót og dómarapróf", new DateOnly(2027, 1, 23), NominationWindow.Closed, 3),
            Upcoming("islandsmot-unglinga", "Íslandsmeistaramót unglinga", new DateOnly(2027, 2, 6), NominationWindow.Open, 1),
        ]));

        // Act
        IRenderedComponent<MyClubPage> cut = _context.Render<MyClubPage>();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".upcoming-meet").Count.ShouldBe(2));
        cut.FindAll("h2")[0].TextContent.ShouldBe("Næstu mót");
        cut.FindAll(".upcoming-meet .claim-row-title").Select(e => e.TextContent).ShouldBe(["Byrjendamót og dómarapróf", "Íslandsmeistaramót unglinga"]);
        cut.FindAll(".upcoming-meet .claim-row-meta").Select(e => e.TextContent.Trim()).ShouldBe(
        [
            "Skráningu lauk 02.01.2027 · 3 skráðir · þyngdarflokkum má breyta til 09.01.2027",
            "Skráningu lýkur 16.01.2027 · 1 skráður",
        ]);
        cut.FindAll(".upcoming-meet-day").Select(e => e.TextContent).ShouldBe(["23", "6"]);
        cut.FindAll(".upcoming-meet-month").Select(e => e.TextContent).ShouldBe(["jan.", "feb."]);
    }

    [Theory]
    [InlineData(1, "1 beiðni")]
    [InlineData(2, "2 beiðnir")]
    [InlineData(11, "11 beiðnir")]
    [InlineData(21, "21 beiðni")]
    public void ShowsWaitingRequestCount_OnTheMeet(int waiting, string pill)
    {
        // Arrange
        Register(Stjarnan, Panel(upcoming:
        [
            Upcoming("islandsmot-unglinga", "Íslandsmeistaramót unglinga", new DateOnly(2027, 2, 6), NominationWindow.Open, 2, waitingRequests: waiting),
        ]));

        // Act
        IRenderedComponent<MyClubPage> cut = _context.Render<MyClubPage>();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".upcoming-meet-requests").TextContent.ShouldBe(pill));
    }

    [Fact]
    public void ShowsNoRequestCount_WithoutWaitingRequests()
    {
        // Arrange
        Register(Stjarnan, Panel(upcoming:
        [
            Upcoming("islandsmot-unglinga", "Íslandsmeistaramót unglinga", new DateOnly(2027, 2, 6), NominationWindow.Open, 2),
        ]));

        // Act
        IRenderedComponent<MyClubPage> cut = _context.Render<MyClubPage>();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".upcoming-meet"));
        cut.FindAll(".upcoming-meet-requests").ShouldBeEmpty();
    }

    [Fact]
    public void LinksToRegistrationPage_ToRegisterWhileOpenAndToViewOnceClosed()
    {
        // Arrange
        Register(Stjarnan, Panel(upcoming:
        [
            Upcoming("byrjendamot", "Byrjendamót", new DateOnly(2027, 1, 23), NominationWindow.Closed, 3),
            Upcoming("islandsmot", "Íslandsmót", new DateOnly(2027, 2, 6), NominationWindow.Open, 0),
        ]));

        // Act
        IRenderedComponent<MyClubPage> cut = _context.Render<MyClubPage>();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".upcoming-meet").Count.ShouldBe(2));
        cut.FindAll(".upcoming-meet a.claim-btn").Select(a => (a.TextContent, a.GetAttribute("href"), a.ClassList.Contains("claim-btn--primary"))).ShouldBe(
        [
            ("Skoða skráningu", "/meets/byrjendamot/registrations", false),
            ("Skrá keppendur", "/meets/islandsmot/registrations", true),
        ]);
    }

    [Fact]
    public void LeavesOutClassChangeDeadline_OnceItHasPassed()
    {
        // Arrange
        Register(Stjarnan, Panel(upcoming:
            [Upcoming("byrjendamot", "Byrjendamót", new DateOnly(2027, 1, 23), NominationWindow.Closed, 11, classesChangeable: false)]));

        // Act
        IRenderedComponent<MyClubPage> cut = _context.Render<MyClubPage>();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".upcoming-meet .claim-row-meta").TextContent.Trim().ShouldBe("Skráningu lauk 02.01.2027 · 11 skráðir"));
    }

    [Fact]
    public void SaysNoMeetIsOpen_AndNamesTheNextToOpen()
    {
        // Arrange
        Register(Stjarnan, Panel(nextOpening: new NextRegistrationOpening("Bikarmeistaramót í klassískum kraftlyftingum", new DateOnly(2027, 3, 10))));

        // Act
        IRenderedComponent<MyClubPage> cut = _context.Render<MyClubPage>();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".upcoming-none .claim-row-title").TextContent.ShouldBe("Engin mót eru opin fyrir skráningu"));
        cut.Find(".upcoming-none .claim-row-meta").TextContent.ShouldBe("Næst opnar Bikarmeistaramót í klassískum kraftlyftingum 10.03.2027");
        cut.FindAll(".upcoming-meet").ShouldBeEmpty();
    }

    [Fact]
    public void SaysNoMeetIsOpen_WithoutMeta_WhenNoMeetHasAnOpeningDay()
    {
        // Arrange
        Register(Stjarnan, Panel());

        // Act
        IRenderedComponent<MyClubPage> cut = _context.Render<MyClubPage>();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".upcoming-none .claim-row-title").TextContent.ShouldBe("Engin mót eru opin fyrir skráningu"));
        cut.FindAll(".upcoming-none .claim-row-meta").ShouldBeEmpty();
    }

    [Fact]
    public void ListsWaitingClaimsWithTheirDetailsAndAnswers()
    {
        // Arrange
        Register(Stjarnan, Panel(waiting: [Waiting(5)]));

        // Act
        IRenderedComponent<MyClubPage> cut = _context.Render<MyClubPage>();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".my-club-claim").Count.ShouldBe(1));
        cut.Find(".my-club-claim .claim-row-title").TextContent.ShouldBe("Guðrún Helgadóttir");
        cut.Find(".my-club-claim .claim-row-meta").TextContent.Trim()
            .ShouldBe("Notandi: Guðrún Helgadóttir, gudrun@example.com · Keppandi: f. 2006, Stjarnan · Send 07.01.2027");
        cut.FindAll(".my-club-claim button").Select(b => b.TextContent).ShouldBe(["Samþykkja", "Hafna"]);
        cut.Find(".claims-heading .claim-pill--count").TextContent.ShouldBe("1");
    }

    [Fact]
    public void ApprovesClaimAndReloads()
    {
        // Arrange
        Register(Stjarnan, Panel(waiting: [Waiting(5)]));
        IRenderedComponent<MyClubPage> cut = _context.Render<MyClubPage>();
        cut.WaitForAssertion(() => cut.FindAll(".my-club-claim").Count.ShouldBe(1));

        // Act
        cut.Find(".my-club-claim .claim-btn--primary").Click();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".my-club-claim").ShouldBeEmpty());
        _handler!.Sent.ShouldBe(["POST /claims/5/approve"]);
        _context.JSInterop.Invocations["Kraftresults.showDialog"].ShouldBeEmpty();
    }

    [Fact]
    public void MarksClaimFromSelfRegisteredAccount_AfterClaimantCount()
    {
        // Arrange
        Register(Stjarnan, Panel(waiting: [Waiting(5, claimants: 2, selfRegistered: true)]));

        // Act
        IRenderedComponent<MyClubPage> cut = _context.Render<MyClubPage>();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".my-club-claim").Count.ShouldBe(1));
        cut.FindAll(".my-club-claim .claim-pill").Select(p => p.TextContent).ShouldBe(["2 vilja þennan keppanda", "Óstaðfest netfang"]);
    }

    [Fact]
    public void LeavesClaimFromAdminCreatedAccountUnmarked()
    {
        // Arrange
        Register(Stjarnan, Panel(waiting: [Waiting(5)]));

        // Act
        IRenderedComponent<MyClubPage> cut = _context.Render<MyClubPage>();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".my-club-claim").Count.ShouldBe(1));
        cut.FindAll(".my-club-claim .claim-pill").ShouldBeEmpty();
    }

    [Fact]
    public void AsksBeforeApprovingClaimFromSelfRegisteredAccount()
    {
        // Arrange
        Register(Stjarnan, Panel(waiting: [Waiting(5, selfRegistered: true)]));
        IRenderedComponent<MyClubPage> cut = _context.Render<MyClubPage>();
        cut.WaitForAssertion(() => cut.FindAll(".my-club-claim").Count.ShouldBe(1));

        // Act
        cut.Find(".my-club-claim .claim-btn--primary").Click();

        // Assert
        _handler!.Sent.ShouldBeEmpty();
        _context.JSInterop.Invocations["Kraftresults.showDialog"].Select(i => i.Arguments[0]).ShouldBe(["approve-claim-dialog"]);
        cut.Find("#approve-claim-dialog .confirm-dialog-title").TextContent.ShouldBe("Samþykkja tengingu");
        cut.Find("#approve-claim-dialog .confirm-dialog-message").TextContent.ShouldBe(
            "Guðrún Helgadóttir stofnaði aðganginn án þess að netfangið væri staðfest. Hafðu samband við keppandann, til dæmis í síma, og fáðu staðfest að þetta sé rétt manneskja. Notandinn sér kennitölu keppandans.");
        IElement confirm = cut.Find("#approve-claim-dialog .btn-confirm");
        confirm.TextContent.Trim().ShouldBe("Samþykkja");
        confirm.ClassList.ShouldContain("btn-confirm--primary");
    }

    [Fact]
    public void ApprovesClaimFromSelfRegisteredAccount_OnceConfirmed()
    {
        // Arrange
        Register(Stjarnan, Panel(waiting: [Waiting(5, selfRegistered: true)]));
        IRenderedComponent<MyClubPage> cut = _context.Render<MyClubPage>();
        cut.WaitForAssertion(() => cut.FindAll(".my-club-claim").Count.ShouldBe(1));
        cut.Find(".my-club-claim .claim-btn--primary").Click();

        // Act
        cut.Find("#approve-claim-dialog .btn-confirm").Click();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".my-club-claim").ShouldBeEmpty());
        _handler!.Sent.ShouldBe(["POST /claims/5/approve"]);
        _context.JSInterop.Invocations["Kraftresults.closeDialog"].Select(i => i.Arguments[0]).ShouldContain("approve-claim-dialog");
    }

    [Fact]
    public void LeavesClaimFromSelfRegisteredAccountWaiting_WhenApprovalIsCancelled()
    {
        // Arrange
        Register(Stjarnan, Panel(waiting: [Waiting(5, selfRegistered: true)]));
        IRenderedComponent<MyClubPage> cut = _context.Render<MyClubPage>();
        cut.WaitForAssertion(() => cut.FindAll(".my-club-claim").Count.ShouldBe(1));
        cut.Find(".my-club-claim .claim-btn--primary").Click();

        // Act
        cut.Find("#approve-claim-dialog .btn-cancel").Click();

        // Assert
        _handler!.Sent.ShouldBeEmpty();
        cut.FindAll(".my-club-claim").Count.ShouldBe(1);
        _context.JSInterop.Invocations["Kraftresults.closeDialog"].Select(i => i.Arguments[0]).ShouldBe(["approve-claim-dialog"]);
    }

    [Fact]
    public void RefreshesTheMenuCount_AfterAnsweringAClaim()
    {
        // Arrange
        Register(Stjarnan, Panel(waiting: [Waiting(5)]));
        IRenderedComponent<MyClubPage> cut = _context.Render<MyClubPage>();
        cut.WaitForAssertion(() => cut.FindAll(".my-club-claim").Count.ShouldBe(1));
        _handler!.Requested.ShouldNotContain("/users/me/waiting-requests");

        // Act
        cut.Find(".my-club-claim .claim-btn--primary").Click();

        // Assert
        cut.WaitForAssertion(() => _handler.Requested.ShouldContain("/users/me/waiting-requests"));
    }

    [Fact]
    public void SaysWhy_WhenClubAdminApprovesOwnClaim()
    {
        // Arrange
        Register(Stjarnan, Panel(waiting: [Waiting(5)]), approveRefusal: ErrorCodes.AthleteClaimsOwnClaim);
        IRenderedComponent<MyClubPage> cut = _context.Render<MyClubPage>();
        cut.WaitForAssertion(() => cut.FindAll(".my-club-claim").Count.ShouldBe(1));

        // Act
        cut.Find(".my-club-claim .claim-btn--primary").Click();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".claims-message").TextContent
            .ShouldBe("Þú getur ekki samþykkt eigin beiðni. Annar stjórnandi félagsins eða KRAFT þarf að gera það."));
        cut.FindAll(".my-club-claim").Count.ShouldBe(1);
    }

    [Fact]
    public void ListsAdminsWithDateAndAppointer_AndOffersRemovingOthersAndSteppingDown()
    {
        // Arrange
        Register(Stjarnan, Panel(admins: [Admin(1, "Anna Prófdóttir", isCaller: true), Admin(2, "Jón Prófsson", isCaller: false)]));

        // Act
        IRenderedComponent<MyClubPage> cut = _context.Render<MyClubPage>();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".my-club-admin").Count.ShouldBe(2));
        IReadOnlyList<AngleSharp.Dom.IElement> rows = cut.FindAll(".my-club-admin");
        rows[0].QuerySelector(".claim-row-title")!.TextContent.ShouldBe("Anna Prófdóttir (þú)");
        rows[0].QuerySelector(".claim-row-meta")!.TextContent.ShouldBe("Frá 04.01.2027, skráð af KRAFT Admin");
        rows[0].QuerySelector("button")!.TextContent.ShouldBe("Hætta sem stjórnandi");
        rows[1].QuerySelector(".claim-row-title")!.TextContent.ShouldBe("Jón Prófsson");
        rows[1].QuerySelector("button")!.TextContent.ShouldBe("Taka af");
        cut.FindAll(".my-club-admin button").ShouldAllBe(b => !b.HasAttribute("disabled"));
    }

    [Fact]
    public void DisablesSteppingDownAndSaysWhy_WhenCallerIsLastAdmin()
    {
        // Arrange
        Register(Stjarnan, Panel(admins: [Admin(1, "Anna Prófdóttir", isCaller: true)]));

        // Act
        IRenderedComponent<MyClubPage> cut = _context.Render<MyClubPage>();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".my-club-admin").Count.ShouldBe(1));
        cut.Find(".my-club-admin button").HasAttribute("disabled").ShouldBeTrue();
        cut.Find(".my-club-admin .claim-row-meta").TextContent
            .ShouldBe("Frá 04.01.2027, skráð af KRAFT Admin · Félagið verður að hafa stjórnanda. Gerðu annan að stjórnanda fyrst.");
    }

    [Fact]
    public void RemovesAnotherAdminOnlyAfterConfirming()
    {
        // Arrange
        Register(Stjarnan, Panel(admins: [Admin(1, "Anna Prófdóttir", isCaller: true), Admin(2, "Jón Prófsson", isCaller: false)]));
        IRenderedComponent<MyClubPage> cut = _context.Render<MyClubPage>();
        cut.WaitForAssertion(() => cut.FindAll(".my-club-admin").Count.ShouldBe(2));
        cut.FindAll(".my-club-admin button")[1].Click();
        _handler!.Sent.ShouldBeEmpty();

        // Act
        cut.Find("#remove-club-admin-dialog .btn-confirm").Click();

        // Assert
        cut.WaitForAssertion(() => _handler.Sent.ShouldBe(["PUT /users/2/club-admin {\"clubId\":null,\"confirmed\":false}"]));
    }

    [Fact]
    public void ClosesPage_AfterSteppingDown()
    {
        // Arrange
        Register(Stjarnan, Panel(admins: [Admin(1, "Anna Prófdóttir", isCaller: true), Admin(2, "Jón Prófsson", isCaller: false)]));
        IRenderedComponent<MyClubPage> cut = _context.Render<MyClubPage>();
        cut.WaitForAssertion(() => cut.FindAll(".my-club-admin").Count.ShouldBe(2));
        cut.FindAll(".my-club-admin button")[0].Click();

        // Act
        cut.Find("#remove-club-admin-dialog .btn-confirm").Click();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".my-club-only").TextContent.ShouldBe("Þessi síða er aðeins fyrir stjórnendur félaga."));
        _handler!.Sent.ShouldBe(["PUT /users/1/club-admin {\"clubId\":null,\"confirmed\":false}"]);
    }

    [Fact]
    public void ListsOtherLinkedUsersWithEmailAndBirthYear()
    {
        // Arrange
        Register(Stjarnan, Panel(linked: [Linked(9, 40)]));

        // Act
        IRenderedComponent<MyClubPage> cut = _context.Render<MyClubPage>();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".my-club-user").Count.ShouldBe(1));
        cut.Find(".my-club-user .claim-row-title").TextContent.ShouldBe("Katrín Jónsdóttir");
        cut.Find(".my-club-user .claim-row-meta").TextContent.ShouldBe("katrin@example.com · f. 2005");
        cut.FindAll(".my-club-user button").Select(b => b.TextContent).ShouldBe(["Gera að stjórnanda", "Rjúfa tengingu"]);
    }

    [Fact]
    public void AppointsLinkedUserToTheClub()
    {
        // Arrange
        Register(Stjarnan, Panel(linked: [Linked(9, 40)]));
        IRenderedComponent<MyClubPage> cut = _context.Render<MyClubPage>();
        cut.WaitForAssertion(() => cut.FindAll(".my-club-user").Count.ShouldBe(1));

        // Act
        cut.FindAll(".my-club-user button")[0].Click();

        // Assert
        cut.WaitForAssertion(() => _handler!.Sent.ShouldBe(["PUT /users/9/club-admin {\"clubId\":12,\"confirmed\":false}"]));
    }

    [Fact]
    public void UndoesLinkOnlyAfterConfirming()
    {
        // Arrange
        Register(Stjarnan, Panel(linked: [Linked(9, 40)]));
        IRenderedComponent<MyClubPage> cut = _context.Render<MyClubPage>();
        cut.WaitForAssertion(() => cut.FindAll(".my-club-user").Count.ShouldBe(1));
        cut.FindAll(".my-club-user button")[1].Click();
        _handler!.Sent.ShouldBeEmpty();

        // Act
        cut.Find("#undo-link-dialog .btn-confirm").Click();

        // Assert
        cut.WaitForAssertion(() => _handler.Sent.ShouldBe(["POST /claims/40/undo"]));
    }

    [Fact]
    public void ShowsTheNewestReload_WhenAnOlderOneArrivesAfterIt()
    {
        // Arrange
        Register(Stjarnan, Panel(requests: [Named(5, "Guðrún Helgadóttir"), Named(6, "Arna Kristjánsdóttir")]), requestAnswerError: ErrorCodes.NominationsAthleteBanned);
        IRenderedComponent<MyClubPage> cut = ApproveBothWithReloadsHeld();
        _handler!.AnswerLoad(1, Panel(requests: [Named(5, "Guðrún Helgadóttir"), Named(6, "Arna Kristjánsdóttir")]));
        cut.WaitForAssertion(() => IsFree(cut.FindAll(".nomination-request")[1]).ShouldBeTrue());

        // Act
        _handler.AnswerLoad(0, Panel(
            admins: [Admin(1, "Anna Prófdóttir", isCaller: true), Admin(2, "Gunnar Gunnarsson", isCaller: false)],
            requests: [Named(5, "Guðrún Helgadóttir"), Named(6, "Arna Kristjánsdóttir")]));

        // Assert
        cut.WaitForAssertion(() => IsFree(cut.FindAll(".nomination-request")[0]).ShouldBeTrue());
        cut.FindAll(".my-club-admin .claim-row-title").Select(t => t.TextContent).ShouldBe(["Anna Prófdóttir (þú)"]);
    }

    [Fact]
    public void KeepsTheNewestReload_WhenAnOlderOneFailsAfterIt()
    {
        // Arrange
        Register(Stjarnan, Panel(requests: [Named(5, "Guðrún Helgadóttir"), Named(6, "Arna Kristjánsdóttir")]), requestAnswerError: ErrorCodes.NominationsAthleteBanned);
        IRenderedComponent<MyClubPage> cut = ApproveBothWithReloadsHeld();
        _handler!.AnswerLoad(1, Panel(requests: [Named(5, "Guðrún Helgadóttir"), Named(6, "Arna Kristjánsdóttir")]));
        cut.WaitForAssertion(() => IsFree(cut.FindAll(".nomination-request")[1]).ShouldBeTrue());

        // Act
        _handler.FailLoad(0);

        // Assert
        cut.WaitForAssertion(() => (cut.FindAll(".error-state").Count > 0 || IsFree(cut.FindAll(".nomination-request")[0])).ShouldBeTrue());
        cut.FindAll(".error-state").ShouldBeEmpty();
    }

    public void Dispose()
    {
        _context.Dispose();
        _handler?.Dispose();
    }

    private static ClubAdminPanel Panel(
        List<WaitingAthleteClaim>? waiting = null,
        List<ClubAdminMember>? admins = null,
        List<ClubLinkedUser>? linked = null,
        List<ClubUpcomingMeet>? upcoming = null,
        NextRegistrationOpening? nextOpening = null,
        List<WaitingNominationRequest>? requests = null) =>
        new(
            12,
            "stjarnan",
            "Stjarnan",
            waiting ?? [],
            admins ?? [Admin(1, "Anna Prófdóttir", isCaller: true)],
            linked ?? [],
            upcoming ?? [],
            nextOpening,
            requests ?? []);

    private static WaitingNominationRequest Named(int id, string athleteName) =>
        Request(id, twoAgeCategories: true) with { AthleteName = athleteName };

    private static WaitingNominationRequest Request(int id, bool twoAgeCategories)
    {
        NominationAgeCategoryOption junior = new("junior", "Unglingaflokkur", [new(3, "63"), new(4, "69")]);
        NominationAgeCategoryOption open = new("open", "Opinn flokkur", [new(3, "63"), new(4, "69"), new(5, "76")]);

        return new(
            id,
            "islandsmot-unglinga",
            "Íslandsmeistaramót unglinga",
            new DateOnly(2027, 2, 6),
            "gudrun-helgadottir",
            "Guðrún Helgadóttir",
            "Unglingaflokkur",
            "69",
            "Stjarnan",
            new DateOnly(2027, 1, 16),
            2006,
            "junior",
            4,
            twoAgeCategories ? [junior, open] : [junior]);
    }

    private static ClubUpcomingMeet Upcoming(string slug, string title, DateOnly startDate, NominationWindow window, int registered, bool classesChangeable = true, int waitingRequests = 0) =>
        new(slug, title, startDate, window, RegistrationDeadlines.For(startDate), registered, classesChangeable, waitingRequests);

    private static WaitingAthleteClaim Waiting(int id, int claimants = 1, bool selfRegistered = false) =>
        new(
            id,
            "Guðrún Helgadóttir",
            "gudrun@example.com",
            "gudrun-helgadottir",
            "Guðrún Helgadóttir",
            2006,
            "Stjarnan",
            new DateTime(2027, 1, 7, 12, 0, 0, DateTimeKind.Utc),
            claimants,
            WaitsOnClub: true,
            UserIsSelfRegistered: selfRegistered);

    private static ClubAdminMember Admin(int userId, string name, bool isCaller) =>
        new(userId, name, AppointedOn, "KRAFT Admin", isCaller);

    private static ClubLinkedUser Linked(int userId, int claimId) =>
        new(userId, claimId, "Katrín Jónsdóttir", "katrin@example.com", "katrin-jonsdottir", "Katrín Jónsdóttir", 2005);

    private static bool IsFree(IElement row) => !row.QuerySelector(".nomination-request-decline")!.HasAttribute("disabled");

    // Approves both requests, the second while the first one's reload is still on its way; both reloads are held.
    private IRenderedComponent<MyClubPage> ApproveBothWithReloadsHeld()
    {
        IRenderedComponent<MyClubPage> cut = _context.Render<MyClubPage>();
        cut.WaitForAssertion(() => cut.FindAll(".nomination-request").Count.ShouldBe(2));
        _handler!.HoldLoads = true;
        cut.FindAll(".nomination-request-approve")[0].Click();
        Eventually.Assert(() => _handler.HeldLoads.ShouldBe(1));
        cut.FindAll(".nomination-request-approve")[1].Click();
        Eventually.Assert(() => _handler.HeldLoads.ShouldBe(2));
        return cut;
    }

    // The page as opened, after the menu has read what waits on the club once.
    private async Task<IRenderedComponent<MyClubPage>> RenderLiveAsync()
    {
        await _context.Services.GetRequiredService<WaitingRequestsState>().RefreshAsync();
        IRenderedComponent<MyClubPage> cut = _context.Render<MyClubPage>();
        await cut.WaitForAssertionAsync(() => cut.Find(".my-club-subtitle"));
        return cut;
    }

    // Someone else changes what waits on the club; the menu's next reading tells the page.
    private async Task ArriveElsewhereAsync(Func<ClubAdminPanel, ClubAdminPanel> change)
    {
        _handler!.ChangeElsewhere(change);
        await _context.Services.GetRequiredService<WaitingRequestsState>().RefreshAsync();
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void Register(CurrentUserClub? administeredClub, ClubAdminPanel panel, string? approveRefusal = null, string? requestAnswerError = null)
    {
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        _handler = new MyClubHandler(administeredClub, panel, approveRefusal, requestAnswerError);
        _context.Services.AddSingleton(new HttpClient(_handler) { BaseAddress = new Uri("http://localhost") });
        _context.Services.AddScoped<MyAthleteState>();
        _context.Services.AddSingleton<TimeProvider>(new ManualTimeProvider());
        _context.Services.AddScoped<WaitingRequestsState>();
        _context.AddAuthorization().SetAuthorized("anna");
    }

    // Answering a claim, stepping down and the rest change what the next GET answers, as the API does.
    // Answering a request at its meet takes it off the panel, unless the API refuses the answer with an error code.
    private sealed class MyClubHandler(CurrentUserClub? administeredClub, ClubAdminPanel panel, string? approveRefusal, string? requestAnswerError) : HttpMessageHandler
    {
        private readonly List<string> _sent = [];
        private readonly List<string> _requested = [];
        private readonly List<TaskCompletionSource<ClubAdminPanel?>> _heldLoads = [];
        private CurrentUserClub? _club = administeredClub;
        private ClubAdminPanel _panel = panel;
        private int _revision = 1;

        // Holds each read of the panel until a test answers it, so reloads can arrive out of order.
        internal bool HoldLoads { get; set; }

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

        internal void AnswerLoad(int index, ClubAdminPanel panel) => HeldLoad(index).SetResult(panel);

        // A held read answered with null fails.
        internal void FailLoad(int index) => HeldLoad(index).SetResult(null);

        internal void ChangeElsewhere(Func<ClubAdminPanel, ClubAdminPanel> change)
        {
            _panel = change(_panel);
            _revision++;
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string path = request.RequestUri!.AbsolutePath;

            if (request.Method == HttpMethod.Get)
            {
                TaskCompletionSource<ClubAdminPanel?>? held = null;

                lock (_sent)
                {
                    _requested.Add(path);

                    if (HoldLoads && path == "/teams/stjarnan/admin-panel")
                    {
                        held = new TaskCompletionSource<ClubAdminPanel?>(TaskCreationOptions.RunContinuationsAsynchronously);
                        _heldLoads.Add(held);
                    }
                }

                if (held is not null)
                {
                    return await held.Task is ClubAdminPanel heldPanel ? Ok(heldPanel) : new HttpResponseMessage(HttpStatusCode.InternalServerError);
                }

                return path switch
                {
                    "/users/me" => Ok(new CurrentUser(null, _club, null)),
                    WaitingRequestsPath => Ok(new WaitingRequestCounts(null, null, $"r{_revision}", [])),
                    _ => Ok(_panel),
                };
            }

            string body = request.Content is null ? string.Empty : " " + await request.Content.ReadAsStringAsync(cancellationToken);

            lock (_sent)
            {
                _sent.Add($"{request.Method} {path}{body}");
            }

            if (approveRefusal is not null && path.EndsWith("/approve", StringComparison.Ordinal))
            {
                return new HttpResponseMessage(HttpStatusCode.Forbidden)
                {
                    Content = JsonContent.Create(new { title = approveRefusal, status = 403 }),
                };
            }

            if (path.StartsWith("/meets/", StringComparison.Ordinal))
            {
                if (requestAnswerError is not null)
                {
                    return new HttpResponseMessage(HttpStatusCode.Conflict)
                    {
                        Content = JsonContent.Create(new ErrorResponse(requestAnswerError, "error")),
                    };
                }

                int nominationId = int.Parse(path.Split('/')[4], System.Globalization.CultureInfo.InvariantCulture);
                _panel = _panel with { WaitingRequests = [.. _panel.WaitingRequests.Where(r => r.NominationId != nominationId)] };
            }
            else if (path.StartsWith("/claims/", StringComparison.Ordinal))
            {
                _panel = _panel with { WaitingClaims = [], LinkedUsers = [] };
            }
            else if (path == "/users/1/club-admin")
            {
                _club = null;
            }

            return new HttpResponseMessage(HttpStatusCode.NoContent);
        }

        private static HttpResponseMessage Ok<T>(T value) =>
            new(HttpStatusCode.OK) { Content = JsonContent.Create(value) };

        private TaskCompletionSource<ClubAdminPanel?> HeldLoad(int index)
        {
            lock (_sent)
            {
                return _heldLoads[index];
            }
        }
    }
}
