using System.Net;
using System.Net.Http.Json;

using AngleSharp.Dom;

using Bunit;
using Bunit.TestDoubles;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.Contracts.Users;
using KRAFT.Results.Web.Client.Features.Meets.Registrations;
using KRAFT.Results.Web.Client.Features.Users.MyAthlete;
using KRAFT.Results.Web.Client.Features.Users.WaitingRequests;

using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Meets.Registrations;

public sealed class ClubRegistrationsPageTests : IDisposable
{
    private const string WaitingRequestsPath = "/users/me/waiting-requests";

    private const string MeetSlug = "islandsmot-2027";
    private static readonly CurrentUserClub Stjarnan = new("stjarnan", "Stjarnan");

    private static readonly NominationMarks NoMarks = new(false, false, false, [], null, new DateOnly(2027, 1, 6), false);

    private readonly BunitContext _context = new();
    private RegistrationsHandler? _handler;

    [Fact]
    public void SaysPageIsOnlyForClubAdmins_WhenUserAdministersNoClub()
    {
        // Arrange
        Register(administeredClub: null, Page());

        // Act
        IRenderedComponent<ClubRegistrationsPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".registrations-only").TextContent.ShouldBe("Þessi síða er aðeins fyrir stjórnendur félaga."));
    }

    [Fact]
    public void ShowsTheMeetBarWithOnlyTheMeetPage_AboveTheMessage_WhenUserAdministersNoClub()
    {
        // Arrange
        Register(administeredClub: null, Page());

        // Act
        IRenderedComponent<ClubRegistrationsPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".registrations-only"));
        cut.FindAll("nav.meet-bar a").Select(a => (a.TextContent, a.GetAttribute("href"))).ShouldBe([("Mótssíða", "/meets/islandsmot-2027")]);
    }

    [Fact]
    public void ShowsTheMeetBarWithSkraningarCurrent_AndTheLinkBackToMyClub_ForAClubAdmin()
    {
        // Arrange
        Register(Stjarnan, Page());

        // Act
        IRenderedComponent<ClubRegistrationsPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll("nav.meet-bar a").Select(a => a.TextContent).ShouldBe(["Mótssíða", "Skráningar"]));
        cut.Find("nav.meet-bar a[aria-current='page']").TextContent.ShouldBe("Skráningar");
        AngleSharp.Dom.IElement back = cut.Find(".registrations-back");
        back.TextContent.ShouldBe("Til baka á Mitt félag");
        back.GetAttribute("href").ShouldBe("/my-club");
        cut.FindAll("a").ShouldNotContain(a => a.TextContent == "Til baka á mótssíðu");
    }

    [Fact]
    public void ShowsMeetAndBothDeadlines()
    {
        // Arrange
        Register(Stjarnan, Page());

        // Act
        IRenderedComponent<ClubRegistrationsPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".registrations-dates span").Select(s => s.TextContent.Trim()).ShouldBe(
        [
            "Íslandsmeistaramót unglinga, 06.02.2027",
            "Skráningu lýkur 16.01.2027",
            "Þyngdarflokkum má breyta til 23.01.2027",
        ]));
        _handler!.Requested.ShouldContain($"/meets/{MeetSlug}/nominations?club=stjarnan");
    }

    [Theory]
    [InlineData(true, "Sendu nöfn aðstoðarmanna í tölvupósti til mótshaldara, með afriti á kraft@kraft.is. Félög með 5 keppendur eða fleiri þurfa líka að útvega dómara.")]
    [InlineData(false, "Sendu nöfn aðstoðarmanna í tölvupósti til mótshaldara, með afriti á kraft@kraft.is.")]
    public void ShowsRefereeSentenceOnlyForChampionship(bool isChampionship, string expected)
    {
        // Arrange
        Register(Stjarnan, Page() with { IsChampionship = isChampionship });

        // Act
        IRenderedComponent<ClubRegistrationsPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".registrations-note").TextContent.ShouldBe(expected));
    }

    [Fact]
    public void ListsWaitingRequestsFirst_WithTheLiftersChoicePreselected()
    {
        // Arrange
        Register(Stjarnan, Page(registered: [Katrin()], requests: [Request()]));

        // Act
        IRenderedComponent<ClubRegistrationsPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find("h2#beidnir").TextContent.ShouldBe("Beiðnir frá keppendum"));
        cut.FindAll(".claims-heading h2").Select(h => h.TextContent).Take(2).ShouldBe(["Beiðnir frá keppendum", "Keppendur í félaginu"]);
        cut.Find(".nomination-request .claim-row-meta").TextContent.ShouldBe("2006 · Óskaði 08.01.2027");
        cut.Find(".nomination-request select[aria-label=Þyngdarflokkur]").GetAttribute("value").ShouldBe("4");
        cut.FindAll(".nomination-request button").Select(b => b.TextContent).ShouldBe(["Samþykkja", "Hafna"]);
    }

    [Fact]
    public void ApprovesRequest_WithTheClassesTheClubChose()
    {
        // Arrange
        Register(Stjarnan, Page(requests: [Request()]));
        IRenderedComponent<ClubRegistrationsPage> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".nomination-request"));
        cut.Find(".nomination-request select[aria-label=Þyngdarflokkur]").Change("3");

        // Act
        cut.Find(".nomination-request-approve").Click();

        // Assert
        cut.WaitForAssertion(() => _handler!.Sent.ShouldBe(
            [$"POST /meets/{MeetSlug}/nominations/12/approval {{\"ageCategorySlug\":\"junior\",\"weightCategoryId\":3,\"requestedAgeCategorySlug\":\"junior\",\"requestedWeightCategoryId\":4}}"]));
    }

    [Fact]
    public void ApprovalRefused_BecauseTheLifterChangedTheRequest_SaysSo_AndPreselectsTheNewClass()
    {
        // Arrange
        NominationRequest changed = Request() with
        {
            WeightCategoryId = 5,
            WeightCategory = "76",
            Options = [new NominationAgeCategoryOption("junior", "Unglingaflokkur", [new(3, "63"), new(4, "69"), new(5, "76")])],
        };
        Register(Stjarnan, Page(requests: [Request()]));
        _handler!.PostAnswer = new HttpResponseMessage(HttpStatusCode.Conflict)
        {
            Content = JsonContent.Create(new ErrorResponse(ErrorCodes.NominationsRequestChanged, "x")),
        };
        _handler.PageAfterPost = Page(requests: [changed]);
        IRenderedComponent<ClubRegistrationsPage> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".nomination-request"));
        cut.Find(".nomination-request select[aria-label=Þyngdarflokkur]").Change("3");

        // Act
        cut.Find(".nomination-request-approve").Click();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".claims-message").TextContent.ShouldBe("Guðrún Helgadóttir: Keppandinn breytti beiðninni. Skoðaðu hana aftur."));
        cut.WaitForAssertion(() => cut.Find(".nomination-request select[aria-label=Þyngdarflokkur]").GetAttribute("value").ShouldBe("5"));
    }

    [Fact]
    public void RefreshesTheMenuCount_AfterApproving()
    {
        // Arrange
        Register(Stjarnan, Page(requests: [Request()]));
        IRenderedComponent<ClubRegistrationsPage> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".nomination-request"));
        cut.Find(".nomination-request select[aria-label=Þyngdarflokkur]").Change("3");
        _handler!.Requested.ShouldNotContain(WaitingRequestsPath);

        // Act
        cut.Find(".nomination-request-approve").Click();

        // Assert
        cut.WaitForAssertion(() => _handler.Requested.ShouldContain(WaitingRequestsPath));
    }

    [Fact]
    public void RefreshesTheMenuCount_AfterDeclining()
    {
        // Arrange
        Register(Stjarnan, Page(requests: [Request()]));
        IRenderedComponent<ClubRegistrationsPage> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".nomination-request"));
        cut.Find(".nomination-request-decline").Click();
        _handler!.Requested.ShouldNotContain(WaitingRequestsPath);

        // Act
        cut.Find("#decline-nomination-request-dialog form").Submit();

        // Assert
        cut.WaitForAssertion(() => _handler.Requested.ShouldContain(WaitingRequestsPath));
    }

    [Fact]
    public void DeclinesRequest_WithTheReason()
    {
        // Arrange
        Register(Stjarnan, Page(requests: [Request()]));
        IRenderedComponent<ClubRegistrationsPage> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".nomination-request"));
        cut.Find(".nomination-request-decline").Click();

        // Act
        cut.Find("#decline-nomination-request-dialog-reason").Input("Of seint");
        cut.Find("#decline-nomination-request-dialog form").Submit();

        // Assert
        cut.WaitForAssertion(() => _handler!.Sent.ShouldBe(
            [$"POST /meets/{MeetSlug}/nominations/12/decline {{\"reason\":\"Of seint\"}}"]));
    }

    [Fact]
    public void ShowsNoRequestSection_WithoutRequests()
    {
        // Arrange
        Register(Stjarnan, Page());

        // Act
        IRenderedComponent<ClubRegistrationsPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find("h2#skradir"));
        cut.FindAll("h2#beidnir").ShouldBeEmpty();
    }

    [Fact]
    public void ListsRegisteredLiftersWithWithdraw()
    {
        // Arrange
        Register(Stjarnan, Page(registered: [Katrin()]));

        // Act
        IRenderedComponent<ClubRegistrationsPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".registered-lifter").Count.ShouldBe(1));
        cut.Find(".registered-lifter .claim-row-meta").TextContent.ShouldBe("2005 · Unglingaflokkur · 63 kg");
        cut.FindAll(".registered-lifter button").Select(b => b.TextContent).ShouldBe(["Breyta", "Afturkalla"]);
    }

    [Fact]
    public void ShowsMarksOnOwnLifters()
    {
        // Arrange
        NominationMarks marks = new(
            RegisteredAfterDeadline: true,
            HasBoardExemption: true,
            KennitalaMissing: true,
            [ErrorCodes.NominationsAthleteBanned],
            null,
            new DateOnly(2027, 1, 6),
            DidNotCompete: false);
        Register(Stjarnan, Page(registered: [Katrin() with { Marks = marks }]));

        // Act
        IRenderedComponent<ClubRegistrationsPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".registered-lifter").Count.ShouldBe(1));
        cut.FindAll(".registered-lifter .nomination-mark").Select(m => m.TextContent).ShouldBe(
            ["Skráð eftir frest", "Kennitölu vantar", "Undanþága stjórnar", "Ekki lengur hlutgengur"]);
        cut.Find(".registered-lifter .nomination-ineligibility").TextContent.Trim().ShouldBe("Í keppnisbanni á mótsdegi.");
    }

    [Fact]
    public void ShowsNoMarks_OnOrdinaryRegistration()
    {
        // Arrange
        Register(Stjarnan, Page(registered: [Katrin()]));

        // Act
        IRenderedComponent<ClubRegistrationsPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".registered-lifter").Count.ShouldBe(1));
        cut.FindAll(".registered-lifter .nomination-mark").ShouldBeEmpty();
    }

    [Fact]
    public void ListsRegistrationsKraftRemoved_WithReasonAndNoActions()
    {
        // Arrange
        Register(Stjarnan, Page(removed: [new RemovedLifter(8, "Davíð Þórsson", "Opinn flokkur", "93", "Í keppnisbanni")]));

        // Act
        IRenderedComponent<ClubRegistrationsPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".removed-lifter").Count.ShouldBe(1));
        cut.Find(".removed-lifter .claim-pill").TextContent.ShouldBe("Fjarlægð af KRAFT");
        cut.Find(".removed-lifter .removed-lifter-reason").TextContent.Trim().ShouldBe("Í keppnisbanni");
        cut.FindAll(".removed-lifter button").ShouldBeEmpty();
    }

    [Fact]
    public void LeavesOutRemovedSection_WhenNothingWasRemoved()
    {
        // Arrange
        Register(Stjarnan, Page(registered: [Katrin()]));

        // Act
        IRenderedComponent<ClubRegistrationsPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".registered-lifter").Count.ShouldBe(1));
        cut.FindAll("#fjarlaegdir").ShouldBeEmpty();
    }

    [Fact]
    public void HidesChange_WhenRegistrationCannotBeChanged()
    {
        // Arrange
        Register(Stjarnan, Page(registered: [Katrin() with { CanChange = false }]));

        // Act
        IRenderedComponent<ClubRegistrationsPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".registered-lifter").Count.ShouldBe(1));
        cut.FindAll(".registered-lifter button").Select(b => b.TextContent).ShouldBe(["Afturkalla"]);
    }

    [Fact]
    public void ChangeDialog_OffersRegisteringChoicesWithCurrentClassesChosen()
    {
        // Arrange
        Register(Stjarnan, Page(registered: [Katrin()]));
        IRenderedComponent<ClubRegistrationsPage> cut = Render();
        cut.WaitForAssertion(() => cut.FindAll(".registered-lifter").Count.ShouldBe(1));

        // Act
        cut.Find(".registered-lifter .registered-change").Click();

        // Assert
        cut.Find("#change-nomination-dialog-title").TextContent.ShouldBe("Breyta skráningu");
        cut.Find("#change-nomination-dialog .change-nomination-lifter").TextContent.ShouldBe("Katrín Jónsdóttir");
        cut.FindAll("#change-nomination-dialog select[aria-label=Aldursflokkur] option").Select(o => o.TextContent).ShouldBe(["Unglingaflokkur", "Opinn flokkur"]);
        cut.Find("#change-nomination-dialog select[aria-label=Aldursflokkur]").GetAttribute("value").ShouldBe("junior");
        cut.FindAll("#change-nomination-dialog select[aria-label=Þyngdarflokkur] option").Select(o => o.TextContent).ShouldBe(["Þyngdarflokkur", "63 kg", "69 kg", "47 kg"]);
        cut.Find("#change-nomination-dialog select[aria-label=Þyngdarflokkur]").GetAttribute("value").ShouldBe("3");
    }

    [Fact]
    public void ChangeDialog_SavesChosenClasses()
    {
        // Arrange
        Register(Stjarnan, Page(registered: [Katrin()]));
        IRenderedComponent<ClubRegistrationsPage> cut = Render();
        cut.WaitForAssertion(() => cut.FindAll(".registered-lifter").Count.ShouldBe(1));
        cut.Find(".registered-lifter .registered-change").Click();

        // Act
        cut.Find("#change-nomination-dialog select[aria-label=Aldursflokkur]").Change("open");
        cut.Find("#change-nomination-dialog select[aria-label=Þyngdarflokkur]").Change("4");
        cut.Find("#change-nomination-dialog form").Submit();

        // Assert
        cut.WaitForAssertion(() => _handler!.Sent.ShouldBe(
            [$"PUT /meets/{MeetSlug}/nominations/7 {{\"ageCategorySlug\":\"open\",\"weightCategoryId\":4}}"]));
        cut.WaitForAssertion(() => _handler!.Requested.Count(r => r.StartsWith($"/meets/{MeetSlug}/nominations", StringComparison.Ordinal)).ShouldBe(2));
    }

    [Fact]
    public void ClubLifterRow_DisablesAgeCategory_WhenOneIsOffered()
    {
        // Arrange
        Register(Stjarnan, Page(others: [Eva()]));

        // Act
        IRenderedComponent<ClubRegistrationsPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".club-lifter select[aria-label=Aldursflokkur]"));
        AngleSharp.Dom.IElement age = cut.Find(".club-lifter select[aria-label=Aldursflokkur]");
        age.HasAttribute("disabled").ShouldBeTrue();
        age.ClassList.ShouldContain("select-locked");
        age.GetAttribute("value").ShouldBe("junior");
    }

    [Fact]
    public void ClubLifterRow_KeepsAgeCategoryEnabled_WhenSeveralAreOffered()
    {
        // Arrange
        Register(Stjarnan, Page(others: [TwoCategoryLifter(3)]));

        // Act
        IRenderedComponent<ClubRegistrationsPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".club-lifter select[aria-label=Aldursflokkur]"));
        AngleSharp.Dom.IElement age = cut.Find(".club-lifter select[aria-label=Aldursflokkur]");
        age.HasAttribute("disabled").ShouldBeFalse();
        age.ClassList.ShouldNotContain("select-locked");
    }

    [Fact]
    public void ChangeDialog_DisablesAgeCategory_WhenOneIsOffered()
    {
        // Arrange
        Register(Stjarnan, Page(registered: [Katrin() with { Options = [Katrin().Options[0]] }]));
        IRenderedComponent<ClubRegistrationsPage> cut = Render();
        cut.WaitForAssertion(() => cut.FindAll(".registered-lifter").Count.ShouldBe(1));

        // Act
        cut.Find(".registered-lifter .registered-change").Click();

        // Assert
        AngleSharp.Dom.IElement age = cut.Find("#change-nomination-dialog select[aria-label=Aldursflokkur]");
        age.HasAttribute("disabled").ShouldBeTrue();
        age.ClassList.ShouldContain("select-locked");
    }

    [Fact]
    public void ChangeDialog_KeepsAgeCategoryEnabled_WhenSeveralAreOffered()
    {
        // Arrange
        Register(Stjarnan, Page(registered: [Katrin()]));
        IRenderedComponent<ClubRegistrationsPage> cut = Render();
        cut.WaitForAssertion(() => cut.FindAll(".registered-lifter").Count.ShouldBe(1));

        // Act
        cut.Find(".registered-lifter .registered-change").Click();

        // Assert
        cut.Find("#change-nomination-dialog select[aria-label=Aldursflokkur]").HasAttribute("disabled").ShouldBeFalse();
    }

    [Fact]
    public void ChangeDialog_SelectsTheOnlyOfferedCategoryAndClearsAWeightClassItLacks_WhenStoredOneIsNotOffered()
    {
        // Arrange
        NominationAgeCategoryOption open = new("open", "Opinn flokkur", [new(3, "63"), new(4, "69")]);
        Register(Stjarnan, Page(registered: [Katrin() with { WeightCategoryId = 5, WeightCategory = "47", Options = [open] }]));
        IRenderedComponent<ClubRegistrationsPage> cut = Render();
        cut.WaitForAssertion(() => cut.FindAll(".registered-lifter").Count.ShouldBe(1));

        // Act
        cut.Find(".registered-lifter .registered-change").Click();

        // Assert
        cut.Find("#change-nomination-dialog select[aria-label=Aldursflokkur]").GetAttribute("value").ShouldBe("open");
        cut.Find("#change-nomination-dialog select[aria-label=Þyngdarflokkur]").GetAttribute("value").ShouldBe(string.Empty);

        // Act
        cut.Find("#change-nomination-dialog select[aria-label=Þyngdarflokkur]").Change("4");
        cut.Find("#change-nomination-dialog form").Submit();

        // Assert
        cut.WaitForAssertion(() => _handler!.Sent.ShouldBe(
            [$"PUT /meets/{MeetSlug}/nominations/7 {{\"ageCategorySlug\":\"open\",\"weightCategoryId\":4}}"]));
    }

    [Fact]
    public void ChangeDialog_ClearsWeightClassTheNewAgeCategoryDoesNotOffer()
    {
        // Arrange
        Register(Stjarnan, Page(registered: [Katrin() with { WeightCategoryId = 5, WeightCategory = "47" }]));
        IRenderedComponent<ClubRegistrationsPage> cut = Render();
        cut.WaitForAssertion(() => cut.FindAll(".registered-lifter").Count.ShouldBe(1));
        cut.Find(".registered-lifter .registered-change").Click();

        // Act
        cut.Find("#change-nomination-dialog select[aria-label=Aldursflokkur]").Change("open");

        // Assert
        cut.Find("#change-nomination-dialog select[aria-label=Þyngdarflokkur]").GetAttribute("value").ShouldBe(string.Empty);
        cut.Find("#change-nomination-dialog button[type=submit]").HasAttribute("disabled").ShouldBeTrue();
    }

    [Fact]
    public void ChangeDialog_SaysUntilWhenClassesCouldChange_WhenServerSaysTheyNoLongerCan()
    {
        // Arrange
        Register(Stjarnan, Page(registered: [Katrin()]));
        _handler!.ChangeAnswer = new HttpResponseMessage(HttpStatusCode.Conflict)
        {
            Content = JsonContent.Create(new ErrorResponse(ErrorCodes.NominationsWeightClassChangesClosed, "closed")),
        };
        IRenderedComponent<ClubRegistrationsPage> cut = Render();
        cut.WaitForAssertion(() => cut.FindAll(".registered-lifter").Count.ShouldBe(1));
        cut.Find(".registered-lifter .registered-change").Click();

        // Act
        cut.Find("#change-nomination-dialog form").Submit();

        // Assert
        cut.WaitForAssertion(() => cut.Find("#change-nomination-dialog [role=alert]").TextContent.ShouldBe("Þyngdarflokkum mátti breyta til 23.01.2027"));
    }

    [Fact]
    public void ShowsChange_WhenClassesCannotChangeButKennitalaIsMissing()
    {
        // Arrange
        Register(Stjarnan, Page(registered: [Katrin() with { CanChange = false, Marks = NoMarks with { KennitalaMissing = true } }]));

        // Act
        IRenderedComponent<ClubRegistrationsPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".registered-lifter").Count.ShouldBe(1));
        cut.FindAll(".registered-lifter button").Select(b => b.TextContent).ShouldBe(["Breyta", "Afturkalla"]);
    }

    [Fact]
    public void ShowsChangeOnly_WhenClassesCannotChangeButKennitalaIsMissing_AndWithdrawalIsClosed()
    {
        // Arrange
        Register(Stjarnan, Page(registered: [Katrin() with { CanChange = false, Marks = NoMarks with { KennitalaMissing = true } }]) with { CanWithdraw = false });

        // Act
        IRenderedComponent<ClubRegistrationsPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".registered-lifter").Count.ShouldBe(1));
        cut.FindAll(".registered-lifter button").Select(b => b.TextContent).ShouldBe(["Breyta"]);
    }

    [Fact]
    public void ClubLifterRow_ShowsChange_WhenClassesCannotChangeButKennitalaIsMissing()
    {
        // Arrange
        Register(Stjarnan, Page(others: [PrefilledEva(), Embla()]));
        _handler!.PageAfterPost = Page(
            registered: [RegisteredEva() with { CanChange = false, Marks = NoMarks with { KennitalaMissing = true } }],
            others: [Embla()]) with { CanWithdraw = false };
        IRenderedComponent<ClubRegistrationsPage> cut = Render();
        cut.WaitForAssertion(() => cut.FindAll(".club-lifter").Count.ShouldBe(2));

        // Act
        cut.FindAll(".club-lifter .claim-btn--primary")[0].Click();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".club-lifter--registered"));
        cut.Find(".club-lifter--registered").QuerySelectorAll("button").Select(b => b.TextContent).ShouldBe(["Breyta"]);
    }

    [Fact]
    public void ClubLifterRow_HidesChange_WhenClassesCannotChangeAndKennitalaIsSaved()
    {
        // Arrange
        Register(Stjarnan, Page(others: [PrefilledEva(), Embla()]));
        _handler!.PageAfterPost = Page(registered: [RegisteredEva() with { CanChange = false }], others: [Embla()]) with { CanWithdraw = false };
        IRenderedComponent<ClubRegistrationsPage> cut = Render();
        cut.WaitForAssertion(() => cut.FindAll(".club-lifter").Count.ShouldBe(2));

        // Act
        cut.FindAll(".club-lifter .claim-btn--primary")[0].Click();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".club-lifter--registered"));
        cut.Find(".club-lifter--registered").QuerySelectorAll(".claim-actions").ShouldBeEmpty();
    }

    [Fact]
    public void ChangeDialog_HasNoKennitalaField_WhenLifterHasOne()
    {
        // Arrange
        Register(Stjarnan, Page(registered: [Katrin()]));
        IRenderedComponent<ClubRegistrationsPage> cut = Render();
        cut.WaitForAssertion(() => cut.FindAll(".registered-lifter").Count.ShouldBe(1));

        // Act
        cut.Find(".registered-lifter .registered-change").Click();

        // Assert
        cut.FindAll("#change-nomination-dialog-kennitala").ShouldBeEmpty();
        cut.FindAll("#change-nomination-dialog .form-hint").ShouldBeEmpty();
    }

    [Fact]
    public void ChangeDialog_OffersKennitala_WhileClassesCanChange_AndLeavesSaveOn()
    {
        // Arrange
        Register(Stjarnan, Page(registered: [MissingKennitala(Katrin())]));
        IRenderedComponent<ClubRegistrationsPage> cut = Render();
        cut.WaitForAssertion(() => cut.FindAll(".registered-lifter").Count.ShouldBe(1));

        // Act
        cut.Find(".registered-lifter .registered-change").Click();

        // Assert
        cut.Find("label[for=change-nomination-dialog-kennitala]").TextContent.ShouldBe("Kennitala");
        cut.Find("#change-nomination-dialog-kennitala").GetAttribute("value").ShouldBeNullOrEmpty();
        cut.Find("#change-nomination-dialog select[aria-label=Aldursflokkur]").HasAttribute("disabled").ShouldBeFalse();
        cut.Find("#change-nomination-dialog select[aria-label=Þyngdarflokkur]").HasAttribute("disabled").ShouldBeFalse();
        cut.Find("#change-nomination-dialog button[type=submit]").HasAttribute("disabled").ShouldBeFalse();
    }

    [Fact]
    public void ChangeDialog_SavesOnlyClasses_WhenKennitalaIsLeftEmpty()
    {
        // Arrange
        Register(Stjarnan, Page(registered: [MissingKennitala(Katrin())]));
        IRenderedComponent<ClubRegistrationsPage> cut = Render();
        cut.WaitForAssertion(() => cut.FindAll(".registered-lifter").Count.ShouldBe(1));
        cut.Find(".registered-lifter .registered-change").Click();

        // Act
        cut.Find("#change-nomination-dialog select[aria-label=Þyngdarflokkur]").Change("4");
        cut.Find("#change-nomination-dialog form").Submit();

        // Assert
        cut.WaitForAssertion(() => _handler!.Sent.ShouldBe(
            [$"PUT /meets/{MeetSlug}/nominations/7 {{\"ageCategorySlug\":\"junior\",\"weightCategoryId\":4}}"]));
    }

    [Fact]
    public void ChangeDialog_SendsKennitalaFirst_ThenChangedClasses_AndReloads()
    {
        // Arrange
        Register(Stjarnan, Page(registered: [MissingKennitala(Katrin())]));
        IRenderedComponent<ClubRegistrationsPage> cut = Render();
        cut.WaitForAssertion(() => cut.FindAll(".registered-lifter").Count.ShouldBe(1));
        cut.Find(".registered-lifter .registered-change").Click();

        // Act
        cut.Find("#change-nomination-dialog-kennitala").Input(" 0505052390 ");
        cut.Find("#change-nomination-dialog select[aria-label=Þyngdarflokkur]").Change("4");
        cut.Find("#change-nomination-dialog form").Submit();

        // Assert
        cut.WaitForAssertion(() => _handler!.Sent.ShouldBe(
        [
            "PUT /athletes/katrin/kennitala {\"kennitala\":\"0505052390\"}",
            $"PUT /meets/{MeetSlug}/nominations/7 {{\"ageCategorySlug\":\"junior\",\"weightCategoryId\":4}}",
        ]));
        cut.WaitForAssertion(() => _handler!.Requested.Count(r => r.StartsWith($"/meets/{MeetSlug}/nominations", StringComparison.Ordinal)).ShouldBe(2));
    }

    [Fact]
    public void ChangeDialog_SendsOnlyKennitala_WhenClassesAreUnchanged()
    {
        // Arrange
        Register(Stjarnan, Page(registered: [MissingKennitala(Katrin())]));
        IRenderedComponent<ClubRegistrationsPage> cut = Render();
        cut.WaitForAssertion(() => cut.FindAll(".registered-lifter").Count.ShouldBe(1));
        cut.Find(".registered-lifter .registered-change").Click();

        // Act
        cut.Find("#change-nomination-dialog-kennitala").Input("0505052390");
        cut.Find("#change-nomination-dialog form").Submit();

        // Assert
        cut.WaitForAssertion(() => _handler!.Requested.Count(r => r.StartsWith($"/meets/{MeetSlug}/nominations", StringComparison.Ordinal)).ShouldBe(2));
        _handler!.Sent.ShouldBe(["PUT /athletes/katrin/kennitala {\"kennitala\":\"0505052390\"}"]);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, ErrorCodes.KennitalaInvalid, "Þetta er ekki gild kennitala. Hún er tíu tölustafir og byrjar á fæðingardeginum.")]
    [InlineData(HttpStatusCode.Conflict, ErrorCodes.KennitalaTaken, "Þessi kennitala er þegar skráð. Hafðu samband við KRAFT.")]
    [InlineData(HttpStatusCode.BadRequest, ErrorCodes.KennitalaDateOfBirthMismatch, "Kennitalan passar ekki við fæðingardaginn. Hafðu samband við KRAFT.")]
    [InlineData(HttpStatusCode.Forbidden, ErrorCodes.KennitalaForbidden, "Keppandinn er nú í öðru félagi. Aðeins KRAFT, keppandinn sjálfur og núverandi félag geta skráð kennitöluna.")]
    [InlineData(HttpStatusCode.Forbidden, ErrorCodes.KennitalaOnlyGlobalAdminChanges, "Aðeins KRAFT getur breytt skráðri kennitölu.")]
    public void ChangeDialog_ShowsRefusalAtKennitala_AndDoesNotSendClasses(HttpStatusCode status, string code, string message)
    {
        // Arrange
        Register(Stjarnan, Page(registered: [MissingKennitala(Katrin())]));
        _handler!.KennitalaAnswer = status == HttpStatusCode.Forbidden
            ? new HttpResponseMessage(status) { Content = Athletes.KennitalaProblem.Forbidden(code) }
            : new HttpResponseMessage(status) { Content = JsonContent.Create(new ErrorResponse(code, "Refused.")) };
        IRenderedComponent<ClubRegistrationsPage> cut = Render();
        cut.WaitForAssertion(() => cut.FindAll(".registered-lifter").Count.ShouldBe(1));
        cut.Find(".registered-lifter .registered-change").Click();

        // Act
        cut.Find("#change-nomination-dialog-kennitala").Input("1234567890");
        cut.Find("#change-nomination-dialog select[aria-label=Þyngdarflokkur]").Change("4");
        cut.Find("#change-nomination-dialog form").Submit();

        // Assert
        cut.WaitForAssertion(() => cut.Find("#change-nomination-dialog-kennitala-error").TextContent.ShouldBe(message));
        IElement input = cut.Find("#change-nomination-dialog-kennitala");
        input.GetAttribute("aria-invalid").ShouldBe("true");
        input.GetAttribute("aria-describedby").ShouldBe("change-nomination-dialog-kennitala-error");
        _handler.Sent.ShouldBe(["PUT /athletes/katrin/kennitala {\"kennitala\":\"1234567890\"}"]);
        _handler.Requested.Count(r => r.StartsWith($"/meets/{MeetSlug}/nominations", StringComparison.Ordinal)).ShouldBe(1);
    }

    [Fact]
    public void ChangeDialog_StaysOpenWithReason_WhenClassesAreRefusedAfterKennitala_AndSavingAgainWorks()
    {
        // Arrange
        Register(Stjarnan, Page(registered: [MissingKennitala(Katrin())]));
        _handler!.ChangeAnswer = new HttpResponseMessage(HttpStatusCode.Conflict)
        {
            Content = JsonContent.Create(new ErrorResponse(ErrorCodes.NominationsWeightClassChangesClosed, "closed")),
        };
        IRenderedComponent<ClubRegistrationsPage> cut = Render();
        cut.WaitForAssertion(() => cut.FindAll(".registered-lifter").Count.ShouldBe(1));
        cut.Find(".registered-lifter .registered-change").Click();
        cut.Find("#change-nomination-dialog-kennitala").Input("0505052390");
        cut.Find("#change-nomination-dialog select[aria-label=Þyngdarflokkur]").Change("4");

        // Act
        cut.Find("#change-nomination-dialog form").Submit();

        // Assert
        cut.WaitForAssertion(() => cut.Find("#change-nomination-dialog .change-nomination-error:not(#change-nomination-dialog-kennitala-error)").TextContent
            .ShouldBe("Þyngdarflokkum mátti breyta til 23.01.2027"));
        cut.FindAll("#change-nomination-dialog-kennitala-error").ShouldBeEmpty();

        // Act
        _handler.ChangeAnswer = null;
        cut.Find("#change-nomination-dialog form").Submit();

        // Assert
        cut.WaitForAssertion(() => _handler.Requested.Count(r => r.StartsWith($"/meets/{MeetSlug}/nominations", StringComparison.Ordinal)).ShouldBe(2));
        _handler.Sent.Count(r => r.StartsWith("PUT /athletes/katrin/kennitala", StringComparison.Ordinal)).ShouldBe(2);
        _handler.Sent.Count(r => r.StartsWith($"PUT /meets/{MeetSlug}/nominations/7", StringComparison.Ordinal)).ShouldBe(2);
    }

    [Fact]
    public void ChangeDialog_LocksClassesWithDeadline_AndSavesOnlyKennitala_WhenClassesCannotChange()
    {
        // Arrange
        Register(Stjarnan, Page(registered: [MissingKennitala(Katrin()) with { CanChange = false }]));
        IRenderedComponent<ClubRegistrationsPage> cut = Render();
        cut.WaitForAssertion(() => cut.FindAll(".registered-lifter").Count.ShouldBe(1));

        // Act
        cut.Find(".registered-lifter .registered-change").Click();

        // Assert
        foreach (string label in new[] { "Aldursflokkur", "Þyngdarflokkur" })
        {
            IElement select = cut.Find($"#change-nomination-dialog select[aria-label={label}]");
            select.HasAttribute("disabled").ShouldBeTrue();
            select.ClassList.ShouldContain("select-locked");
            select.GetAttribute("aria-describedby").ShouldBe("change-nomination-dialog-locked");
        }

        cut.Find("#change-nomination-dialog-locked").TextContent.ShouldBe("Þyngdarflokkum mátti breyta til 23.01.2027");
        cut.Find("#change-nomination-dialog button[type=submit]").HasAttribute("disabled").ShouldBeTrue();

        // Act
        cut.Find("#change-nomination-dialog-kennitala").Input("0505052390");
        cut.Find("#change-nomination-dialog button[type=submit]").HasAttribute("disabled").ShouldBeFalse();
        cut.Find("#change-nomination-dialog form").Submit();

        // Assert
        cut.WaitForAssertion(() => _handler!.Requested.Count(r => r.StartsWith($"/meets/{MeetSlug}/nominations", StringComparison.Ordinal)).ShouldBe(2));
        _handler!.Sent.ShouldBe(["PUT /athletes/katrin/kennitala {\"kennitala\":\"0505052390\"}"]);
    }

    [Fact]
    public void ChangeDialog_SaysLifterHasResult_WhenParticipationLocksClasses()
    {
        // Arrange
        Register(Stjarnan, Page(registered: [MissingKennitala(Katrin()) with { CanChange = false, HasParticipation = true }]));
        IRenderedComponent<ClubRegistrationsPage> cut = Render();
        cut.WaitForAssertion(() => cut.FindAll(".registered-lifter").Count.ShouldBe(1));

        // Act
        cut.Find(".registered-lifter .registered-change").Click();

        // Assert
        cut.Find("#change-nomination-dialog-locked").TextContent.ShouldBe("Keppandinn er þegar skráður í úrslit mótsins");
        cut.Find("#change-nomination-dialog select[aria-label=Þyngdarflokkur]").HasAttribute("disabled").ShouldBeTrue();
    }

    [Fact]
    public void ChangeDialog_KeepsSaveOff_WhenKennitalaIsOnlySpaces_AndClassesCannotChange()
    {
        // Arrange
        Register(Stjarnan, Page(registered: [MissingKennitala(Katrin()) with { CanChange = false }]));
        IRenderedComponent<ClubRegistrationsPage> cut = Render();
        cut.WaitForAssertion(() => cut.FindAll(".registered-lifter").Count.ShouldBe(1));
        cut.Find(".registered-lifter .registered-change").Click();

        // Act
        cut.Find("#change-nomination-dialog-kennitala").Input("   ");

        // Assert
        cut.Find("#change-nomination-dialog button[type=submit]").HasAttribute("disabled").ShouldBeTrue();
    }

    [Fact]
    public void RegistersLifterWithChosenClasses()
    {
        // Arrange
        Register(Stjarnan, Page(others: [Eva()]));
        IRenderedComponent<ClubRegistrationsPage> cut = Render();
        cut.WaitForAssertion(() => cut.FindAll(".club-lifter").Count.ShouldBe(1));
        cut.Find(".club-lifter .claim-btn--primary").HasAttribute("disabled").ShouldBeTrue();

        // Act
        cut.Find(".club-lifter select[aria-label=Þyngdarflokkur]").Change("3");
        cut.Find(".club-lifter .claim-btn--primary").Click();

        // Assert
        cut.WaitForAssertion(() => _handler!.Sent.ShouldBe(
            [$"POST /meets/{MeetSlug}/nominations {{\"athleteSlug\":\"eva\",\"ageCategorySlug\":\"junior\",\"weightCategoryId\":3,\"hasBoardExemption\":false}}"]));
    }

    [Fact]
    public void PrefillsTheClassOfTheLatestRecentResult_SoOneTapRegisters()
    {
        // Arrange
        Register(Stjarnan, Page(others: [Eva() with { SuggestedWeightCategoryId = 4, SuggestedFromMeetOn = new DateOnly(2026, 3, 14) }]));
        IRenderedComponent<ClubRegistrationsPage> cut = Render();
        cut.WaitForAssertion(() => cut.FindAll(".club-lifter").Count.ShouldBe(1));
        cut.Find(".club-lifter select[aria-label=Þyngdarflokkur]").GetAttribute("value").ShouldBe("4");
        cut.Find(".club-lifter .claim-row-meta").TextContent.Trim().ShouldBe("2007");

        // Act
        cut.Find(".club-lifter .claim-btn--primary").Click();

        // Assert
        cut.WaitForAssertion(() => _handler!.Sent.ShouldBe(
            [$"POST /meets/{MeetSlug}/nominations {{\"athleteSlug\":\"eva\",\"ageCategorySlug\":\"junior\",\"weightCategoryId\":4,\"hasBoardExemption\":false}}"]));
    }

    [Fact]
    public void LeavesTheClassEmpty_AndSaysThereIsNoRecentResult_WithoutASuggestion()
    {
        // Arrange
        Register(Stjarnan, Page(others: [Eva()]));

        // Act
        IRenderedComponent<ClubRegistrationsPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".club-lifter").Count.ShouldBe(1));
        cut.Find(".club-lifter select[aria-label=Þyngdarflokkur]").GetAttribute("value").ShouldBe(string.Empty);
        cut.Find(".club-lifter .claim-btn--primary").HasAttribute("disabled").ShouldBeTrue();
        cut.Find(".club-lifter .claim-row-meta").TextContent.Trim().ShouldBe("2007 · Engin nýleg úrslit, veldu þyngdarflokk");
    }

    [Fact]
    public void LeavesTheClassEmpty_AndAsksForOne_WhenTheMeetDoesNotOfferTheSuggestedClass()
    {
        // Arrange
        Register(Stjarnan, Page(others: [Eva() with { SuggestedWeightCategoryId = 9, SuggestedFromMeetOn = new DateOnly(2026, 3, 14) }]));

        // Act
        IRenderedComponent<ClubRegistrationsPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".club-lifter").Count.ShouldBe(1));
        cut.Find(".club-lifter select[aria-label=Þyngdarflokkur]").GetAttribute("value").ShouldBe(string.Empty);
        cut.Find(".club-lifter .claim-btn--primary").HasAttribute("disabled").ShouldBeTrue();
        cut.Find(".club-lifter .claim-row-meta").TextContent.Trim().ShouldBe("2007 · Veldu þyngdarflokk");
    }

    [Fact]
    public void RegistersTheChosenClasses_WhenTheSuggestionIsChanged()
    {
        // Arrange
        Register(Stjarnan, Page(others: [TwoCategoryLifter(suggested: 4)]));
        IRenderedComponent<ClubRegistrationsPage> cut = Render();
        cut.WaitForAssertion(() => cut.FindAll(".club-lifter").Count.ShouldBe(1));

        // Act
        cut.Find(".club-lifter select[aria-label=Aldursflokkur]").Change("open");
        cut.Find(".club-lifter select[aria-label=Þyngdarflokkur]").Change("3");
        cut.Find(".club-lifter .claim-btn--primary").Click();

        // Assert
        cut.WaitForAssertion(() => _handler!.Sent.ShouldBe(
            [$"POST /meets/{MeetSlug}/nominations {{\"athleteSlug\":\"eva\",\"ageCategorySlug\":\"open\",\"weightCategoryId\":3,\"hasBoardExemption\":false}}"]));
    }

    [Fact]
    public void KeepsTheSuggestedClass_WhenTheNewAgeCategoryOffersIt()
    {
        // Arrange
        Register(Stjarnan, Page(others: [TwoCategoryLifter(suggested: 4)]));
        IRenderedComponent<ClubRegistrationsPage> cut = Render();
        cut.WaitForAssertion(() => cut.FindAll(".club-lifter").Count.ShouldBe(1));

        // Act
        cut.Find(".club-lifter select[aria-label=Aldursflokkur]").Change("open");

        // Assert
        cut.Find(".club-lifter select[aria-label=Þyngdarflokkur]").GetAttribute("value").ShouldBe("4");
        cut.Find(".club-lifter .claim-btn--primary").HasAttribute("disabled").ShouldBeFalse();
    }

    [Fact]
    public void ClearsTheSuggestedClass_WhenTheNewAgeCategoryDoesNotOfferIt()
    {
        // Arrange
        Register(Stjarnan, Page(others: [TwoCategoryLifter(suggested: 5)]));
        IRenderedComponent<ClubRegistrationsPage> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".club-lifter select[aria-label=Þyngdarflokkur]").GetAttribute("value").ShouldBe("5"));

        // Act
        cut.Find(".club-lifter select[aria-label=Aldursflokkur]").Change("open");

        // Assert
        cut.Find(".club-lifter select[aria-label=Þyngdarflokkur]").GetAttribute("value").ShouldBe(string.Empty);
        cut.Find(".club-lifter .claim-btn--primary").HasAttribute("disabled").ShouldBeTrue();
        cut.Find(".club-lifter .claim-row-meta").TextContent.Trim().ShouldBe("2007 · Veldu þyngdarflokk");
    }

    [Fact]
    public void OffersOnlyAgeCategoriesAndClassesTheServerGives()
    {
        // Arrange
        Register(Stjarnan, Page(others: [Eva()]));

        // Act
        IRenderedComponent<ClubRegistrationsPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".club-lifter").Count.ShouldBe(1));
        cut.FindAll(".club-lifter select[aria-label=Aldursflokkur] option").Select(o => o.TextContent).ShouldBe(["Unglingaflokkur"]);
        cut.FindAll(".club-lifter select[aria-label=Þyngdarflokkur] option").Select(o => o.TextContent).ShouldBe(["Þyngdarflokkur", "63 kg", "69 kg"]);
    }

    [Fact]
    public void ShowsRefusalsInWordsWithoutAWayToChoose_WhenSearched()
    {
        // Arrange
        ClubLifter hildur = Lifter("hildur", "Hildur Björnsdóttir", 2004, ClubLifterStatus.Refused, [ErrorCodes.NominationsMembershipTooShort]) with
        {
            JoinedOn = new DateOnly(2026, 12, 1),
            MemberRequiredFrom = new DateOnly(2026, 11, 6),
        };
        ClubLifter lilja = Lifter("lilja", "Lilja Karlsdóttir", 2005, ClubLifterStatus.Refused, [ErrorCodes.NominationsAthleteBanned]);
        ClubLifter anna = Lifter("anna", "Anna Prófdóttir", 1990, ClubLifterStatus.Refused, [ErrorCodes.NominationsAgeGroupNotOffered]);
        Register(Stjarnan, Page(others: [hildur, lilja, anna]) with { AgeGroups = MeetAgeGroups.Juniors });
        IRenderedComponent<ClubRegistrationsPage> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".registrations-search"));

        // Act
        cut.Find(".registrations-search").Input("dóttir");

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".club-lifter--refused").Count.ShouldBe(3));
        cut.FindAll(".club-lifter-why").Select(e => e.TextContent).ShouldBe(
        [
            "Byrjaði í félagi 01.12.2026. Þarf að hafa verið í félagi frá 06.11.2026.",
            "Í keppnisbanni á mótsdegi.",
            "Mótið er aðeins fyrir unglinga.",
        ]);
        cut.FindAll(".club-lifter--refused button").ShouldBeEmpty();
        cut.FindAll(".club-lifter--refused select").ShouldBeEmpty();
    }

    [Fact]
    public void HidesRefusedLiftersWhoCannotBeFixed_UntilSearched()
    {
        // Arrange
        ClubLifter lilja = Lifter("lilja", "Lilja Karlsdóttir", 2005, ClubLifterStatus.Refused, [ErrorCodes.NominationsAthleteBanned]);
        ClubLifter hildur = Lifter("hildur", "Hildur Björnsdóttir", 2004, ClubLifterStatus.Refused, [ErrorCodes.NominationsMembershipTooShort]);
        ClubLifter bannedNewcomer = Lifter("sif", "Sif Jónsdóttir", 2004, ClubLifterStatus.Refused, [ErrorCodes.NominationsMembershipTooShort, ErrorCodes.NominationsAthleteBanned]) with
        {
            CorrectableEntry = new CorrectableClubHistoryEntry(42, 5, new DateOnly(2026, 12, 1)),
        };
        ClubLifter oldMasters = Lifter("anna", "Anna Prófdóttir", 1960, ClubLifterStatus.Refused, [ErrorCodes.NominationsAgeGroupNotOffered]);
        Register(Stjarnan, Page(others: [Eva(), lilja, hildur, bannedNewcomer, oldMasters]) with { AgeGroups = MeetAgeGroups.Juniors });

        // Act
        IRenderedComponent<ClubRegistrationsPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".club-lifter .claim-row-title").Select(e => e.TextContent).ShouldBe(["Eva Ármannsdóttir"]));
    }

    [Fact]
    public void ListsFixableLiftersOpen_WhetherRecentOrNot()
    {
        // Arrange
        ClubLifter freyja = Lifter("freyja", "Freyja Einarsdóttir", 2006, ClubLifterStatus.LacksKennitala, [ErrorCodes.NominationsKennitalaMissing]) with { IsRecent = false };
        ClubLifter hildur = Lifter("hildur", "Hildur Björnsdóttir", 2004, ClubLifterStatus.Refused, [ErrorCodes.NominationsMembershipTooShort, ErrorCodes.NominationsKennitalaMissing]) with
        {
            CorrectableEntry = new CorrectableClubHistoryEntry(41, 5, new DateOnly(2026, 12, 1)),
            IsRecent = false,
        };
        Register(Stjarnan, Page(others: [Eva(), freyja, hildur]));

        // Act
        IRenderedComponent<ClubRegistrationsPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".club-lifter .claim-row-title").Select(e => e.TextContent).ShouldBe(
            ["Eva Ármannsdóttir", "Freyja Einarsdóttir", "Hildur Björnsdóttir"]));
        cut.FindAll(".registrations-fold").ShouldBeEmpty();
    }

    [Fact]
    public void FoldsRegistrableLiftersWhoAreNotRecent()
    {
        // Arrange
        ClubLifter nanna = Lifter("nanna", "Nanna Ólafsdóttir", 1999, ClubLifterStatus.Registrable, []) with
        {
            Options = [new NominationAgeCategoryOption("open", "Opinn flokkur", [new(3, "63")])],
            IsRecent = false,
        };
        Register(Stjarnan, Page(others: [Eva(), nanna]));
        IRenderedComponent<ClubRegistrationsPage> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".registrations-fold").TextContent.ShouldContain("Hafa ekki keppt nýlega (1)"));
        cut.FindAll(".club-lifter .claim-row-title").Select(e => e.TextContent).ShouldBe(["Eva Ármannsdóttir"]);

        // Act
        cut.Find(".registrations-fold").Click();

        // Assert
        cut.FindAll(".club-lifter .claim-row-title").Select(e => e.TextContent).ShouldBe(["Eva Ármannsdóttir", "Nanna Ólafsdóttir"]);
        cut.Find(".registrations-fold").GetAttribute("aria-expanded").ShouldBe("true");
    }

    [Fact]
    public void SaysNobodyToRegister_WhenTheOpenListIsEmpty()
    {
        // Arrange
        ClubLifter lilja = Lifter("lilja", "Lilja Karlsdóttir", 2005, ClubLifterStatus.Refused, [ErrorCodes.NominationsAthleteBanned]);
        Register(Stjarnan, Page(others: [lilja]));

        // Act
        IRenderedComponent<ClubRegistrationsPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".registrations-empty").TextContent.ShouldBe("Engir keppendur til að skrá"));
    }

    [Fact]
    public void SearchShowsMatchesOfEveryKind_IgnoringCase()
    {
        // Arrange
        ClubLifter nanna = Lifter("nanna", "Nanna Ólafsdóttir", 1999, ClubLifterStatus.Registrable, []) with
        {
            Options = [new NominationAgeCategoryOption("open", "Opinn flokkur", [new(3, "63")])],
            IsRecent = false,
        };
        ClubLifter lilja = Lifter("lilja", "Lilja Karlsdóttir", 2005, ClubLifterStatus.Refused, [ErrorCodes.NominationsAthleteBanned]);
        Register(Stjarnan, Page(registered: [Katrin()], others: [Eva(), nanna, lilja], requests: [Request()]));
        IRenderedComponent<ClubRegistrationsPage> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".registrations-search"));

        // Act
        cut.Find(".registrations-search").Input("DÓTTIR");

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".club-lifter .claim-row-title").Select(e => e.TextContent).ShouldBe(
            ["Eva Ármannsdóttir", "Nanna Ólafsdóttir", "Lilja Karlsdóttir", "Katrín Jónsdóttir", "Guðrún Helgadóttir"]));
        cut.FindAll(".registrations-fold").ShouldBeEmpty();
        cut.Find(".club-lifter--registered .claim-row-meta").TextContent.ShouldContain("Skráð");
        cut.Find(".club-lifter--waiting .claim-row-meta").TextContent.ShouldContain("Hefur óskað eftir skráningu");
        cut.FindAll(".club-lifter--waiting button").ShouldBeEmpty();
    }

    [Fact]
    public void SearchMatchesAccentsExactly()
    {
        // Arrange
        Register(Stjarnan, Page(others: [Eva()]));
        IRenderedComponent<ClubRegistrationsPage> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".registrations-search"));

        // Act
        cut.Find(".registrations-search").Input("armann");

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".club-lifter").ShouldBeEmpty());
    }

    [Fact]
    public void ClearingTheSearch_RestoresTheLists()
    {
        // Arrange
        ClubLifter lilja = Lifter("lilja", "Lilja Karlsdóttir", 2005, ClubLifterStatus.Refused, [ErrorCodes.NominationsAthleteBanned]);
        Register(Stjarnan, Page(others: [Eva(), lilja]));
        IRenderedComponent<ClubRegistrationsPage> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".registrations-search"));
        cut.Find(".registrations-search").Input("lilja");

        // Act
        cut.Find(".registrations-search").Input("  ");

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".club-lifter .claim-row-title").Select(e => e.TextContent).ShouldBe(["Eva Ármannsdóttir"]));
    }

    [Fact]
    public void ListsMembersAboveRegistered_WithACountLinkingToThem_WhileOpen()
    {
        // Arrange
        Register(Stjarnan, Page(registered: [Katrin()], others: [Eva()]));

        // Act
        IRenderedComponent<ClubRegistrationsPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".claims-heading h2").Select(h => h.TextContent).ShouldBe(["Keppendur í félaginu", "Skráðir"]));
        cut.Find(".registrations-count").TextContent.ShouldBe("1 skráður");
        cut.Find(".registrations-count").GetAttribute("href").ShouldBe("#skradir");
    }

    [Fact]
    public void ListsRegisteredAboveMembers_WithoutCountLink_WhenNotOpen()
    {
        // Arrange
        Register(Stjarnan, Page(registered: [Katrin()], others: [Eva()]) with { Window = NominationWindow.Closed });

        // Act
        IRenderedComponent<ClubRegistrationsPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".claims-heading h2").Select(h => h.TextContent).ShouldBe(["Skráðir", "Keppendur í félaginu"]));
        cut.FindAll(".registrations-count").ShouldBeEmpty();
    }

    [Fact]
    public void Registering_BusiesOnlyThatRow()
    {
        // Arrange
        Register(Stjarnan, Page(others: [PrefilledEva(), Embla()]));
        _handler!.PostGate = new TaskCompletionSource();
        IRenderedComponent<ClubRegistrationsPage> cut = Render();
        cut.WaitForAssertion(() => cut.FindAll(".club-lifter").Count.ShouldBe(2));

        // Act
        cut.FindAll(".club-lifter .claim-btn--primary")[0].Click();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".club-lifter .claim-btn--primary")[0].HasAttribute("disabled").ShouldBeTrue());
        cut.FindAll(".club-lifter .claim-btn--primary")[1].HasAttribute("disabled").ShouldBeFalse();
        cut.Find(".add-club-lifter").HasAttribute("disabled").ShouldBeFalse();
        _handler.PostGate.SetResult();
    }

    [Fact]
    public void Registering_KeepsTheRowInPlace_WithItsClassesAndActions()
    {
        // Arrange
        Register(Stjarnan, Page(others: [PrefilledEva(), Embla()]));
        _handler!.PageAfterPost = Page(registered: [RegisteredEva()], others: [Embla()]);
        IRenderedComponent<ClubRegistrationsPage> cut = Render();
        cut.WaitForAssertion(() => cut.FindAll(".club-lifter").Count.ShouldBe(2));

        // Act
        cut.FindAll(".club-lifter .claim-btn--primary")[0].Click();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".registered-lifter").Count.ShouldBe(1));
        cut.FindAll(".club-lifter .claim-row-title").Select(e => e.TextContent).ShouldBe(["Eva Ármannsdóttir", "Embla Sigurðardóttir"]);
        IElement eva = cut.Find(".club-lifter--registered");
        eva.QuerySelector(".claim-row-meta")!.TextContent.Trim().ShouldBe("Unglingaflokkur · 69 kg Skráð");
        eva.QuerySelectorAll("button").Select(b => b.TextContent).ShouldBe(["Breyta", "Afturkalla"]);
        cut.Find("#skradir + .claim-pill").TextContent.ShouldBe("1");
    }

    [Fact]
    public void WithdrawingAJustRegisteredLifter_PutsTheRowBackInItsList()
    {
        // Arrange
        Register(Stjarnan, Page(others: [PrefilledEva(), Embla()]));
        _handler!.PageAfterPost = Page(registered: [RegisteredEva()], others: [Embla()]);
        IRenderedComponent<ClubRegistrationsPage> cut = Render();
        cut.WaitForAssertion(() => cut.FindAll(".club-lifter").Count.ShouldBe(2));
        cut.FindAll(".club-lifter .claim-btn--primary")[0].Click();
        cut.WaitForAssertion(() => cut.Find(".club-lifter--registered"));
        _handler.PageAfterPost = null;
        _handler.PageAfterDelete = Page(others: [PrefilledEva(), Embla()]);

        // Act
        cut.Find(".club-lifter--registered .claim-btn--danger").Click();
        cut.Find("#withdraw-nomination-dialog .btn-confirm").Click();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".club-lifter--registered").ShouldBeEmpty());
        cut.FindAll(".club-lifter .claim-btn--primary").Count.ShouldBe(2);
    }

    [Fact]
    public void OffersKennitala_WhenLifterLacksOnlyKennitalaAndDateOfBirth()
    {
        // Arrange
        ClubLifter sara = Lifter("sara", "Sara Pálsdóttir", null, ClubLifterStatus.LacksKennitala, [ErrorCodes.NominationsDateOfBirthMissing, ErrorCodes.NominationsKennitalaMissing]);
        Register(Stjarnan, Page(others: [sara]));

        // Act
        IRenderedComponent<ClubRegistrationsPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".club-lifter").Count.ShouldBe(1));
        cut.Find(".club-lifter .claim-row-meta").TextContent.Trim().ShouldBe("Fæðingardag vantar · Kennitala þarf að vera skráð");
        cut.Find(".club-lifter button").TextContent.ShouldBe("Skrá kennitölu");
        cut.FindAll(".club-lifter select").ShouldBeEmpty();
    }

    [Fact]
    public void SavingKennitala_SendsItForTheLifterAndReloads()
    {
        // Arrange
        ClubLifter freyja = Lifter("freyja", "Freyja Einarsdóttir", 2006, ClubLifterStatus.LacksKennitala, [ErrorCodes.NominationsKennitalaMissing]);
        Register(Stjarnan, Page(others: [freyja]));
        IRenderedComponent<ClubRegistrationsPage> cut = Render();
        cut.WaitForAssertion(() => cut.FindAll(".club-lifter").Count.ShouldBe(1));
        cut.Find(".club-lifter button").Click();

        // Act
        cut.Find(".kennitala-input").Input("0606062390");
        cut.Find(".kennitala-dialog form").Submit();

        // Assert
        cut.WaitForAssertion(() => _handler!.Sent.ShouldBe(["PUT /athletes/freyja/kennitala {\"kennitala\":\"0606062390\"}"]));
        cut.WaitForAssertion(() => _handler!.Requested.Count(r => r.StartsWith($"/meets/{MeetSlug}/nominations", StringComparison.Ordinal)).ShouldBe(2));
    }

    [Theory]
    [InlineData(NominationWindow.Open, "Katrín Jónsdóttir, 63 kg.")]
    [InlineData(NominationWindow.Closed, "Katrín Jónsdóttir, 63 kg. Skráningu er lokið, svo aðeins KRAFT getur skráð keppandann aftur.")]
    public void WithdrawDialog_SaysOnlyKraftRegistersAgainAfterDeadline(NominationWindow window, string expected)
    {
        // Arrange
        Register(Stjarnan, Page(registered: [Katrin()]) with { Window = window });
        IRenderedComponent<ClubRegistrationsPage> cut = Render();
        cut.WaitForAssertion(() => cut.FindAll(".registered-lifter").Count.ShouldBe(1));

        // Act
        cut.Find(".registered-lifter .claim-btn--danger").Click();

        // Assert
        cut.WaitForAssertion(() => cut.Find("#withdraw-nomination-dialog-message").TextContent.ShouldBe(expected));
    }

    [Fact]
    public void Withdraws_AfterConfirming()
    {
        // Arrange
        Register(Stjarnan, Page(registered: [Katrin()]));
        IRenderedComponent<ClubRegistrationsPage> cut = Render();
        cut.WaitForAssertion(() => cut.FindAll(".registered-lifter").Count.ShouldBe(1));
        cut.Find(".registered-lifter .claim-btn--danger").Click();

        // Act
        cut.Find("#withdraw-nomination-dialog .btn-confirm").Click();

        // Assert
        cut.WaitForAssertion(() => _handler!.Sent.ShouldBe([$"DELETE /meets/{MeetSlug}/nominations/7"]));
    }

    [Theory]
    [InlineData(NominationWindow.NotTaken, "Mótið tekur ekki við skráningum")]
    [InlineData(NominationWindow.NotOpenYet, "Skráning opnar 06.01.2027")]
    [InlineData(NominationWindow.Closed, "Skráningu lauk 16.01.2027")]
    public void ShowsWindowAndNoRegisterButton_WhenRegistrationIsNotOpen(NominationWindow window, string expected)
    {
        // Arrange
        Register(Stjarnan, Page(others: [Eva()]) with { Window = window });

        // Act
        IRenderedComponent<ClubRegistrationsPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".registrations-window").TextContent.ShouldBe(expected));
        cut.FindAll(".club-lifter button").ShouldBeEmpty();
    }

    [Theory]
    [InlineData(NominationWindow.Open)]
    [InlineData(NominationWindow.Closed)]
    public void OffersAddingNewLifter_InEveryWindowState(NominationWindow window)
    {
        // Arrange
        Register(Stjarnan, Page() with { Window = window });

        // Act
        IRenderedComponent<ClubRegistrationsPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".add-club-lifter").TextContent.ShouldBe("Bæta við nýjum keppanda"));
    }

    [Fact]
    public void NewLifterDialog_ShowsDateOfBirthFromKennitala()
    {
        // Arrange
        Register(Stjarnan, Page());
        IRenderedComponent<ClubRegistrationsPage> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".add-club-lifter").Click());

        // Act
        cut.Find("#new-club-lifter-dialog-kennitala").Input("090909-2340");

        // Assert
        cut.WaitForAssertion(() => cut.Find(".new-club-lifter-birth").TextContent.Trim().ShouldBe("Fæðingardagur: 09.09.2009."));
    }

    [Fact]
    public void NewLifterDialog_KeepsAddOff_UntilEveryFieldIsFilled()
    {
        // Arrange
        Register(Stjarnan, Page());
        IRenderedComponent<ClubRegistrationsPage> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".add-club-lifter").Click());

        // Act
        FillNewLifter(cut, startDate: null);

        // Assert
        cut.Find("#new-club-lifter-dialog .btn-action").HasAttribute("disabled").ShouldBeTrue();
        cut.Find("#new-club-lifter-dialog-country").GetAttribute("value").ShouldBe("ISL");
    }

    [Fact]
    public void NewLifterDialog_SendsLifterForTheClubAndReloads()
    {
        // Arrange
        Register(Stjarnan, Page());
        IRenderedComponent<ClubRegistrationsPage> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".add-club-lifter").Click());
        FillNewLifter(cut, startDate: "2026-09-01");

        // Act
        cut.Find("#new-club-lifter-dialog form").Submit();

        // Assert
        cut.WaitForAssertion(() => _handler!.Sent.ShouldBe(
            ["POST /teams/stjarnan/athletes {\"kennitala\":\"0909092340\",\"firstName\":\"Nanna\",\"lastName\":\"N\\u00FDli\\u00F0ad\\u00F3ttir\",\"gender\":\"f\",\"countryCode\":\"ISL\",\"clubStartDate\":\"2026-09-01\"}"]));
        cut.WaitForAssertion(() => _handler!.Requested.Count(r => r.StartsWith($"/meets/{MeetSlug}/nominations", StringComparison.Ordinal)).ShouldBe(2));
    }

    [Theory]
    [InlineData(ErrorCodes.AthletesKennitalaInOtherClub, "Þessi keppandi er skráður í annað félag. Hafðu samband við KRAFT til að skrá félagaskipti.")]
    [InlineData(ErrorCodes.AthletesKennitalaInClub, "Þessi keppandi er þegar í félaginu.")]
    public void NewLifterDialog_SaysWhereKennitalaBelongs_AndKeepsAddOffUntilItChanges(string code, string expected)
    {
        // Arrange
        Register(Stjarnan, Page());
        _handler!.PostAnswer = new HttpResponseMessage(HttpStatusCode.Conflict) { Content = JsonContent.Create(new ErrorResponse(code, "x")) };
        IRenderedComponent<ClubRegistrationsPage> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".add-club-lifter").Click());
        FillNewLifter(cut, startDate: "2026-09-01");

        // Act
        cut.Find("#new-club-lifter-dialog form").Submit();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".new-club-lifter-refusal").TextContent.ShouldBe(expected));
        cut.Find("#new-club-lifter-dialog .btn-action").HasAttribute("disabled").ShouldBeTrue();
        cut.Find("#new-club-lifter-dialog-kennitala").Input("0909092350");
        cut.Find("#new-club-lifter-dialog .btn-action").HasAttribute("disabled").ShouldBeFalse();
    }

    [Fact]
    public void NewLifterDialog_SaysToContactKraft_WhenSameNameAndDateOfBirthExist()
    {
        // Arrange
        Register(Stjarnan, Page());
        _handler!.PostAnswer = new HttpResponseMessage(HttpStatusCode.Conflict)
        {
            Content = JsonContent.Create(new ErrorResponse(ErrorCodes.AthletesAlreadyExists, "x")),
        };
        IRenderedComponent<ClubRegistrationsPage> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".add-club-lifter").Click());
        FillNewLifter(cut, startDate: "2026-09-01");

        // Act
        cut.Find("#new-club-lifter-dialog form").Submit();

        // Assert
        cut.WaitForAssertion(() => cut.Find("#new-club-lifter-dialog .club-lifter-dialog-error").TextContent.ShouldBe("Þessi keppandi er þegar skráður. Hafðu samband við KRAFT."));
    }

    [Fact]
    public void OffersDateCorrection_OnLifterRefusedForTimeInTheClub()
    {
        // Arrange
        ClubLifter hildur = Lifter("hildur", "Hildur Björnsdóttir", 2004, ClubLifterStatus.Refused, [ErrorCodes.NominationsMembershipTooShort]) with
        {
            JoinedOn = new DateOnly(2026, 12, 1),
            CorrectableEntry = new CorrectableClubHistoryEntry(41, 5, new DateOnly(2026, 12, 1)),
        };
        Register(Stjarnan, Page(others: [hildur]));
        IRenderedComponent<ClubRegistrationsPage> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".correct-joining-date").TextContent.ShouldBe("Leiðrétta dagsetningu"));

        // Act
        cut.Find(".correct-joining-date").Click();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".correct-joining-date-notice").TextContent.ShouldBe("Var 01.12.2026. KRAFT sér að félagið breytti dagsetningunni."));
        cut.Find("#correct-joining-date-dialog .club-lifter-dialog-lifter").TextContent.ShouldBe("Hildur Björnsdóttir");
    }

    [Fact]
    public void DateCorrection_SendsTheDateForTheEntryAndReloads()
    {
        // Arrange
        ClubLifter hildur = Lifter("hildur", "Hildur Björnsdóttir", 2004, ClubLifterStatus.Refused, [ErrorCodes.NominationsMembershipTooShort]) with
        {
            CorrectableEntry = new CorrectableClubHistoryEntry(41, 5, new DateOnly(2026, 12, 1)),
        };
        Register(Stjarnan, Page(others: [hildur]));
        IRenderedComponent<ClubRegistrationsPage> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".correct-joining-date").Click());
        cut.Find("#correct-joining-date-dialog-start-date").Change("2026-09-01");

        // Act
        cut.Find("#correct-joining-date-dialog form").Submit();

        // Assert
        cut.WaitForAssertion(() => _handler!.Sent.ShouldBe(["PUT /athletes/hildur/clubhistory/41 {\"clubId\":5,\"startDate\":\"2026-09-01\"}"]));
        cut.WaitForAssertion(() => _handler!.Requested.Count(r => r.StartsWith($"/meets/{MeetSlug}/nominations", StringComparison.Ordinal)).ShouldBe(2));
    }

    public void Dispose()
    {
        _context.Dispose();
        _handler?.Dispose();
    }

    private static RegisteredLifter Katrin() => new(
        7,
        "katrin",
        "Katrín Jónsdóttir",
        2005,
        "junior",
        "Unglingaflokkur",
        3,
        "63",
        CanChange: true,
        HasParticipation: false,
        [
            new NominationAgeCategoryOption("junior", "Unglingaflokkur", [new(3, "63"), new(4, "69"), new(5, "47")]),
            new NominationAgeCategoryOption("open", "Opinn flokkur", [new(3, "63"), new(4, "69")]),
        ],
        NoMarks);

    private static RegisteredLifter MissingKennitala(RegisteredLifter lifter) =>
        lifter with { Marks = lifter.Marks with { KennitalaMissing = true } };

    private static ClubLifter Eva() => Lifter("eva", "Eva Ármannsdóttir", 2007, ClubLifterStatus.Registrable, []) with
    {
        Options = [new NominationAgeCategoryOption("junior", "Unglingaflokkur", [new(3, "63"), new(4, "69")])],
    };

    private static ClubLifter TwoCategoryLifter(int suggested) => Lifter("eva", "Eva Ármannsdóttir", 2007, ClubLifterStatus.Registrable, []) with
    {
        Options =
        [
            new NominationAgeCategoryOption("junior", "Unglingaflokkur", [new(3, "63"), new(4, "69"), new(5, "47")]),
            new NominationAgeCategoryOption("open", "Opinn flokkur", [new(3, "63"), new(4, "69")]),
        ],
        SuggestedWeightCategoryId = suggested,
        SuggestedFromMeetOn = new DateOnly(2026, 3, 14),
    };

    // A lifter who competed or joined this year or last, unless the test says otherwise.
    private static ClubLifter Lifter(string slug, string name, int? birthYear, ClubLifterStatus status, IReadOnlyList<string> refusals) =>
        new(slug, name, birthYear, status, refusals, null, new DateOnly(2027, 1, 6), [], IsRecent: true);

    private static ClubLifter Embla() => Lifter("embla", "Embla Sigurðardóttir", 2005, ClubLifterStatus.Registrable, []) with
    {
        Options = [new NominationAgeCategoryOption("junior", "Unglingaflokkur", [new(3, "63"), new(4, "69")])],
        SuggestedWeightCategoryId = 3,
        SuggestedFromMeetOn = new DateOnly(2026, 3, 14),
    };

    private static ClubLifter PrefilledEva() => Eva() with { SuggestedWeightCategoryId = 4, SuggestedFromMeetOn = new DateOnly(2026, 3, 14) };

    private static RegisteredLifter RegisteredEva() => new(
        9,
        "eva",
        "Eva Ármannsdóttir",
        2007,
        "junior",
        "Unglingaflokkur",
        4,
        "69",
        CanChange: true,
        HasParticipation: false,
        [new NominationAgeCategoryOption("junior", "Unglingaflokkur", [new(3, "63"), new(4, "69")])],
        NoMarks);

    private static NominationRequest Request() =>
        new(
            12,
            "gudrun",
            "Guðrún Helgadóttir",
            2006,
            "Stjarnan",
            new DateOnly(2027, 1, 8),
            "junior",
            "Unglingaflokkur",
            4,
            "69",
            [new NominationAgeCategoryOption("junior", "Unglingaflokkur", [new(3, "63"), new(4, "69")])]);

    private static MeetNominations Page(
        IReadOnlyList<RegisteredLifter>? registered = null,
        IReadOnlyList<ClubLifter>? others = null,
        IReadOnlyList<RemovedLifter>? removed = null,
        IReadOnlyList<NominationRequest>? requests = null) =>
        new(
            MeetSlug,
            "Íslandsmeistaramót unglinga",
            new DateOnly(2027, 2, 6),
            IsChampionship: false,
            MeetAgeGroups.None,
            new DateOnly(2027, 1, 6),
            RegistrationDeadlines.For(new DateOnly(2027, 2, 6)),
            NominationWindow.Open,
            CanWithdraw: true,
            "stjarnan",
            "Stjarnan",
            registered ?? [],
            others ?? [],
            removed ?? [],
            requests ?? []);

    private static void FillNewLifter(IRenderedComponent<ClubRegistrationsPage> cut, string? startDate)
    {
        cut.Find("#new-club-lifter-dialog-kennitala").Input("0909092340");
        cut.Find("#new-club-lifter-dialog-first-name").Input("Nanna");
        cut.Find("#new-club-lifter-dialog-last-name").Input("Nýliðadóttir");
        cut.Find("#new-club-lifter-dialog-gender").Change("f");

        if (startDate is not null)
        {
            cut.Find("#new-club-lifter-dialog-club-start-date").Change(startDate);
        }
    }

    private IRenderedComponent<ClubRegistrationsPage> Render() =>
        _context.Render<ClubRegistrationsPage>(parameters => parameters.Add(p => p.Slug, MeetSlug));

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void Register(CurrentUserClub? administeredClub, MeetNominations page)
    {
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        _handler = new RegistrationsHandler(administeredClub, page);
        _context.Services.AddSingleton(new HttpClient(_handler) { BaseAddress = new Uri("http://localhost") });
        _context.Services.AddScoped<MyAthleteState>();
        _context.Services.AddSingleton<TimeProvider>(new ManualTimeProvider());
        _context.Services.AddScoped<WaitingRequestsState>();
        _context.AddAuthorization().SetAuthorized("anna");
    }

    private sealed class RegistrationsHandler(CurrentUserClub? administeredClub, MeetNominations page) : HttpMessageHandler
    {
        private readonly List<string> _sent = [];
        private readonly List<string> _requested = [];
        private MeetNominations _page = page;

        // The page the server answers once a registration is sent.
        internal MeetNominations? PageAfterPost { get; set; }

        // The page the server answers once a registration is withdrawn.
        internal MeetNominations? PageAfterDelete { get; set; }

        // Holds every registration until released, so a test sees the page while one is sent.
        internal TaskCompletionSource? PostGate { get; set; }

        internal HttpResponseMessage? ChangeAnswer { get; set; }

        internal HttpResponseMessage? KennitalaAnswer { get; set; }

        internal HttpResponseMessage? PostAnswer { get; set; }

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

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string path = request.RequestUri!.PathAndQuery;

            // The meet bar's answer: "Skráningar" for a club admin, nothing for anyone else. It is kept out of Requested,
            // which lists the page's own reads.
            if (request.Method == HttpMethod.Get && path.EndsWith("/management", StringComparison.Ordinal))
            {
                return Ok(new Contracts.Meets.MeetManagement(administeredClub is not null, false, false, [], false, false));
            }

            if (request.Method == HttpMethod.Get)
            {
                lock (_sent)
                {
                    _requested.Add(path);
                }

                lock (_sent)
                {
                    return path == "/users/me"
                        ? Ok(new CurrentUser(null, administeredClub, null))
                        : Ok(_page);
                }
            }

            string body = request.Content is null ? string.Empty : " " + await request.Content.ReadAsStringAsync(cancellationToken);

            lock (_sent)
            {
                _sent.Add($"{request.Method} {path}{body}");
            }

            if (request.Method == HttpMethod.Put && path.StartsWith("/meets/", StringComparison.Ordinal))
            {
                return ChangeAnswer ?? new HttpResponseMessage(HttpStatusCode.NoContent);
            }

            if (request.Method == HttpMethod.Put && KennitalaAnswer is not null)
            {
                return KennitalaAnswer;
            }

            if (request.Method == HttpMethod.Put)
            {
                return Ok(new Contracts.Athletes.AthleteKennitala("060606-2390"));
            }

            if (request.Method == HttpMethod.Post && PostGate is not null)
            {
                await PostGate.Task;
            }

            if (request.Method == HttpMethod.Post && PageAfterPost is not null)
            {
                lock (_sent)
                {
                    _page = PageAfterPost;
                }
            }

            if (request.Method == HttpMethod.Post && PostAnswer is not null)
            {
                return PostAnswer;
            }

            if (request.Method == HttpMethod.Delete && PageAfterDelete is not null)
            {
                lock (_sent)
                {
                    _page = PageAfterDelete;
                }
            }

            return request.Method == HttpMethod.Post
                ? new HttpResponseMessage(HttpStatusCode.Created) { Content = JsonContent.Create(new CreatedNomination(9)) }
                : new HttpResponseMessage(HttpStatusCode.NoContent);
        }

        private static HttpResponseMessage Ok<T>(T value) =>
            new(HttpStatusCode.OK) { Content = JsonContent.Create(value) };
    }
}
