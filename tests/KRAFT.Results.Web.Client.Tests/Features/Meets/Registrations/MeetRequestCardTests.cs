using System.Net;
using System.Net.Http.Json;

using Bunit;
using Bunit.TestDoubles;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Contracts.Claims;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.Contracts.Users;
using KRAFT.Results.Web.Client.Features.Meets.Registrations;
using KRAFT.Results.Web.Client.Features.Users.MyAthlete;

using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Meets.Registrations;

public sealed class MeetRequestCardTests : IDisposable
{
    private const string MeetSlug = "islandsmot-unglinga";
    private static readonly DateOnly StartDate = new(2027, 2, 6);
    private static readonly DateOnly AnswerBy = new(2027, 1, 16);

    private readonly BunitContext _context = new();
    private RequestHandler? _handler;

    [Fact]
    public void OffersToAsk_WhenTheLifterMayCompete()
    {
        // Arrange
        Register(linked: true, [], [Requestable([])]);

        // Act
        IRenderedComponent<MeetRequestCard> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".meet-request-card .claim-row-title").TextContent.ShouldBe("Viltu keppa?"));
        cut.Find(".meet-request-card .claim-row-meta").TextContent.ShouldBe("Félagið þitt, Stjarnan, samþykkir og skráir þig í síðasta lagi 16.01.2027.");
        cut.Find(".meet-request-ask").TextContent.ShouldBe("Óska eftir skráningu");
    }

    [Fact]
    public void ShowsWhy_InsteadOfTheButton_WhenTheLifterCannotCompete()
    {
        // Arrange
        Register(linked: true, [], [Requestable([ErrorCodes.NominationsMembershipTooShort])]);

        // Act
        IRenderedComponent<MeetRequestCard> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".meet-request-card .claim-row-title").TextContent.ShouldBe("Þú getur ekki keppt á þessu móti"));
        cut.Find(".meet-request-why").TextContent.ShouldBe("Þú byrjaðir í félagi 01.12.2026. Á meistaramóti þarf að hafa verið í félagi frá 06.11.2026.");
        cut.FindAll(".meet-request-ask").ShouldBeEmpty();
    }

    [Fact]
    public void ShowsWaitingRequest_WithTheLastDayAndWithdraw()
    {
        // Arrange
        Register(linked: true, [Mine(MyRegistrationStatus.Waiting)], []);

        // Act
        IRenderedComponent<MeetRequestCard> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".meet-request-card .claim-row-title").TextContent.Trim().ShouldBe("Bíður samþykkis félags"));
        cut.Find(".meet-request-card .claim-row-meta").TextContent.ShouldBe("Opinn flokkur · 69 kg · félagið þarf að svara í síðasta lagi 16.01.2027");
        cut.FindAll(".meet-request-card .claim-actions button").Select(b => b.TextContent).ShouldBe(["Breyta", "Draga til baka"]);
    }

    [Fact]
    public void OffersNoChange_OnARegistration()
    {
        // Arrange
        Register(linked: true, [Mine(MyRegistrationStatus.Registered)], []);

        // Act
        IRenderedComponent<MeetRequestCard> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".meet-request-card .claim-row-title").TextContent.ShouldBe("Skráð"));
        cut.FindAll(".meet-request-change").ShouldBeEmpty();
    }

    [Fact]
    public void Change_OpensTheDialogWithTheRequestedClasses_WithoutKennitala()
    {
        // Arrange
        Register(linked: true, [Mine(MyRegistrationStatus.Waiting)], []);
        IRenderedComponent<MeetRequestCard> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".meet-request-change"));

        // Act
        cut.Find(".meet-request-change").Click();

        // Assert
        cut.Find("#request-nomination-dialog-title").TextContent.ShouldBe("Breyta beiðni");
        cut.Find("#request-nomination-dialog-age").GetAttribute("value").ShouldBe("open");
        cut.Find("#request-nomination-dialog-weight").GetAttribute("value").ShouldBe("4");
        cut.FindAll("#request-nomination-dialog-kennitala").ShouldBeEmpty();
    }

    [Fact]
    public void Change_SendsTheNewClassesForTheRequest_AndReloads()
    {
        // Arrange
        Register(linked: true, [Mine(MyRegistrationStatus.Waiting)], []);
        IRenderedComponent<MeetRequestCard> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".meet-request-change"));
        cut.Find(".meet-request-change").Click();
        int loads = _handler!.Requested.Count(p => p == "/users/me/nominations");

        // Act
        cut.Find("#request-nomination-dialog-weight").Change("3");
        cut.Find("#request-nomination-dialog form").Submit();

        // Assert
        cut.WaitForAssertion(() => _handler.Changed.ShouldHaveSingleItem().ShouldBe(($"/meets/{MeetSlug}/nominations/requests/7", new ChangeNominationRequestCommand("open", 3))));
        cut.WaitForAssertion(() => _handler.Requested.Count(p => p == "/users/me/nominations").ShouldBe(loads + 1));
    }

    [Theory]
    [InlineData(ErrorCodes.NominationsRequestNotWaiting)]
    [InlineData(ErrorCodes.NominationsRegistrationClosed)]
    public void Change_Refused_SaysItFailed_AndReloads(string code)
    {
        // Arrange
        Register(linked: true, [Mine(MyRegistrationStatus.Waiting)], []);
        _handler!.ChangeAnswer = new HttpResponseMessage(HttpStatusCode.Conflict) { Content = JsonContent.Create(new ErrorResponse(code, "x")) };
        IRenderedComponent<MeetRequestCard> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".meet-request-change"));
        cut.Find(".meet-request-change").Click();
        int loads = _handler.Requested.Count(p => p == "/users/me/nominations");

        // Act
        cut.Find("#request-nomination-dialog form").Submit();

        // Assert
        cut.WaitForAssertion(() => cut.Find("#request-nomination-dialog .nomination-dialog-error").TextContent.ShouldBe("Villa kom upp. Reyndu aftur síðar."));
        cut.WaitForAssertion(() => _handler.Requested.Count(p => p == "/users/me/nominations").ShouldBe(loads + 1));
    }

    [Fact]
    public void WithdrawsTheRequest_AndReloads()
    {
        // Arrange
        Register(linked: true, [Mine(MyRegistrationStatus.Waiting)], []);
        IRenderedComponent<MeetRequestCard> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".meet-request-withdraw"));

        // Act
        cut.Find(".meet-request-withdraw").Click();

        // Assert
        cut.WaitForAssertion(() => _handler!.Deleted.ShouldContain($"/meets/{MeetSlug}/nominations/requests/7"));
    }

    [Fact]
    public void ShowsNothingAndAsksNothing_WithoutALinkedAthlete_WhenRegistrationIsClosed()
    {
        // Arrange
        Register(linked: false, [], [Requestable([])]);

        // Act
        IRenderedComponent<MeetRequestCard> cut = Render();

        // Assert
        cut.WaitForAssertion(() => _handler!.Requested.ShouldContain("/users/me"));
        cut.FindAll(".meet-request-card").ShouldBeEmpty();
        _handler!.Requested.ShouldNotContain("/users/me/nominations");
    }

    [Fact]
    public void SendsTheRequest_WithTheChosenClassesAndKennitala()
    {
        // Arrange
        Register(linked: true, [], [Requestable([], hasKennitala: false)]);
        IRenderedComponent<MeetRequestCard> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".meet-request-ask"));
        cut.Find(".meet-request-ask").Click();

        // Act
        cut.Find("#request-nomination-dialog-weight").Change("4");
        cut.Find("#request-nomination-dialog-kennitala").Input("010190-2939");
        cut.Find("#request-nomination-dialog form").Submit();

        // Assert
        cut.WaitForAssertion(() => _handler!.Sent.ShouldHaveSingleItem().ShouldBe(new RequestNominationCommand("open", 4, "010190-2939")));
    }

    [Fact]
    public void Dialog_PrefillsTheClassOfTheLatestRecentResult_WithTheMeetDate()
    {
        // Arrange
        Register(linked: true, [], [Requestable([]) with { SuggestedWeightCategoryId = 4, SuggestedFromMeetOn = new DateOnly(2026, 3, 14) }]);
        IRenderedComponent<MeetRequestCard> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".meet-request-ask"));

        // Act
        cut.Find(".meet-request-ask").Click();

        // Assert
        cut.Find("#request-nomination-dialog-weight").GetAttribute("value").ShouldBe("4");
        cut.Find(".request-nomination-suggested").TextContent.ShouldBe("Úr síðasta mótinu þínu, 14.03.2026.");
        cut.Find("#request-nomination-dialog button[type=submit]").HasAttribute("disabled").ShouldBeFalse();
    }

    [Fact]
    public void Dialog_SendsAnotherChosenClass_AndDropsTheSuggestionLine()
    {
        // Arrange
        Register(linked: true, [], [Requestable([]) with { SuggestedWeightCategoryId = 4, SuggestedFromMeetOn = new DateOnly(2026, 3, 14) }]);
        IRenderedComponent<MeetRequestCard> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".meet-request-ask"));
        cut.Find(".meet-request-ask").Click();

        // Act
        cut.Find("#request-nomination-dialog-weight").Change("3");
        cut.Find("#request-nomination-dialog form").Submit();

        // Assert
        cut.FindAll(".request-nomination-suggested").ShouldBeEmpty();
        cut.WaitForAssertion(() => _handler!.Sent.ShouldHaveSingleItem().ShouldBe(new RequestNominationCommand("open", 3, null)));
    }

    [Fact]
    public void Dialog_LeavesTheClassEmpty_WhenTheMeetDoesNotOfferTheSuggestedClass()
    {
        // Arrange
        Register(linked: true, [], [Requestable([]) with { SuggestedWeightCategoryId = 9, SuggestedFromMeetOn = new DateOnly(2026, 3, 14) }]);
        IRenderedComponent<MeetRequestCard> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".meet-request-ask"));

        // Act
        cut.Find(".meet-request-ask").Click();

        // Assert
        cut.Find("#request-nomination-dialog-weight").GetAttribute("value").ShouldBe(string.Empty);
        cut.FindAll(".request-nomination-suggested").ShouldBeEmpty();
        cut.Find("#request-nomination-dialog button[type=submit]").HasAttribute("disabled").ShouldBeTrue();
    }

    [Theory]
    [InlineData(4, "4")]
    [InlineData(5, "")]
    public void Dialog_KeepsTheClass_OnlyWhenTheNewAgeCategoryOffersIt(int suggested, string expected)
    {
        // Arrange
        Register(linked: true, [], [TwoCategoryRequestable(suggested)]);
        IRenderedComponent<MeetRequestCard> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".meet-request-ask"));
        cut.Find(".meet-request-ask").Click();
        cut.Find("#request-nomination-dialog-weight").GetAttribute("value").ShouldBe(suggested.ToString(System.Globalization.CultureInfo.InvariantCulture));

        // Act
        cut.Find("#request-nomination-dialog-age").Change("open");

        // Assert
        cut.Find("#request-nomination-dialog-weight").GetAttribute("value").ShouldBe(expected);
    }

    [Fact]
    public void Visitor_IsAskedToSignIn_AndReturnedToTheMeet()
    {
        // Arrange
        Register(linked: false, [], [], signedIn: false);

        // Act
        IRenderedComponent<MeetRequestCard> cut = Render(OpenMeet());

        // Assert
        cut.WaitForAssertion(() => cut.Find(".meet-request-card .claim-row-title").TextContent.ShouldBe("Viltu keppa?"));
        cut.Find(".meet-request-card .claim-row-meta").TextContent.ShouldBe("Skráðu þig inn til að óska eftir skráningu.");
        AngleSharp.Dom.IElement login = cut.Find(".meet-request-login");
        login.TextContent.ShouldBe("Skrá inn");
        login.GetAttribute("href").ShouldBe($"/login?returnUrl=%2Fmeets%2F{MeetSlug}");
        _handler!.Requested.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void Visitor_SeesNoCard_WhenRegistrationIsClosedOrTheMeetIsInternational(bool isRegistrationOpen, bool isInternational)
    {
        // Arrange
        Register(linked: false, [], [], signedIn: false);

        // Act
        IRenderedComponent<MeetRequestCard> cut = Render(ClubRegistrationBarTests.Meet() with { IsRegistrationOpen = isRegistrationOpen, IsInternational = isInternational });

        // Assert
        cut.FindAll(".meet-request-card").ShouldBeEmpty();
    }

    [Fact]
    public void Unlinked_SeesTheSearch_AndAsksForNoRegistrations()
    {
        // Arrange
        Register(linked: false, [], [Requestable([])]);

        // Act
        IRenderedComponent<MeetRequestCard> cut = Render(OpenMeet());

        // Assert
        cut.WaitForAssertion(() => cut.Find(".meet-claim-search-input").GetAttribute("aria-label").ShouldBe("Leita að nafni"));
        cut.Find(".meet-request-card .claim-row-title").TextContent.ShouldBe("Viltu keppa?");
        cut.Find(".meet-request-card .claim-row-meta").TextContent.ShouldBe("Finndu þig á listanum til að byrja.");
        cut.Find(".meet-claim-hint").TextContent.ShouldBe("Finnurðu þig ekki? Biddu félagið þitt að bæta þér við.");
        _handler!.Requested.ShouldNotContain("/users/me/nominations");
    }

    [Fact]
    public void Unlinked_SeesNoCard_OnAnInternationalMeet()
    {
        // Arrange
        Register(linked: false, [], []);

        // Act
        IRenderedComponent<MeetRequestCard> cut = Render(OpenMeet() with { IsInternational = true });

        // Assert
        cut.WaitForAssertion(() => _handler!.Requested.ShouldContain("/users/me"));
        cut.FindAll(".meet-request-card").ShouldBeEmpty();
    }

    [Fact]
    public void Search_ListsNamedAthletesWithBirthYearAndClub()
    {
        // Arrange
        Register(linked: false, [], []);
        IRenderedComponent<MeetRequestCard> cut = Render(OpenMeet());
        cut.WaitForAssertion(() => cut.Find(".meet-claim-search-input"));

        // Act
        cut.Find(".meet-claim-search-input").Input(" si ");

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".meet-claim-result").Count.ShouldBe(2));
        _handler!.Requested.ShouldContain("/athletes?search=si");
        cut.FindAll(".meet-claim-result .claim-row-title").Select(t => t.TextContent).ShouldBe(["Sigríður Jónsdóttir", "Sigurður Pálsson"]);
        cut.FindAll(".meet-claim-result .claim-row-meta").Select(t => t.TextContent).ShouldBe(["1994 · Stjarnan", "Ármann"]);
    }

    [Fact]
    public void Search_SendsNothing_BelowTwoCharacters()
    {
        // Arrange
        Register(linked: false, [], []);
        IRenderedComponent<MeetRequestCard> cut = Render(OpenMeet());
        cut.WaitForAssertion(() => cut.Find(".meet-claim-search-input"));

        // Act
        cut.Find(".meet-claim-search-input").Input(" s ");

        // Assert
        cut.FindAll(".meet-claim-result").ShouldBeEmpty();
        _handler!.Requested.ShouldNotContain(p => p.StartsWith("/athletes", StringComparison.Ordinal));
    }

    [Fact]
    public void Search_SaysItFailed_WhenTheSearchFails()
    {
        // Arrange
        Register(linked: false, [], []);
        _handler!.SearchFails = true;
        IRenderedComponent<MeetRequestCard> cut = Render(OpenMeet());
        cut.WaitForAssertion(() => cut.Find(".meet-claim-search-input"));

        // Act
        cut.Find(".meet-claim-search-input").Input("si");

        // Assert
        cut.WaitForAssertion(() => cut.Find(".meet-claim-message").TextContent.ShouldBe("Villa kom upp. Reyndu aftur síðar."));
    }

    [Fact]
    public void Picking_AClaimableAthlete_OffersThisIsMe()
    {
        // Arrange
        Register(linked: false, [], []);
        IRenderedComponent<MeetRequestCard> cut = SearchFor("si");

        // Act
        cut.FindAll(".meet-claim-result")[0].Click();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".meet-claim-claim").TextContent.ShouldBe("Þetta er ég"));
        _handler!.Requested.ShouldContain("/athletes/sigridur-jonsdottir/claim");
        cut.Find(".meet-claim-picked .claim-row-title").TextContent.ShouldBe("Sigríður Jónsdóttir");
        cut.FindAll(".meet-claim-result").ShouldBeEmpty();
    }

    [Theory]
    [InlineData(AthleteClaimOffer.NotOffered)]
    [InlineData(AthleteClaimOffer.Waiting)]
    public void Picking_AnAthleteThatCannotBeClaimed_SaysToContactKraft(AthleteClaimOffer offer)
    {
        // Arrange
        Register(linked: false, [], []);
        _handler!.ClaimOffer = offer;
        IRenderedComponent<MeetRequestCard> cut = SearchFor("si");

        // Act
        cut.FindAll(".meet-claim-result")[0].Click();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".meet-claim-message").TextContent.ShouldBe("Ekki er hægt að tengjast þessum keppanda. Hafðu samband við KRAFT."));
        cut.FindAll(".meet-claim-claim").ShouldBeEmpty();
    }

    [Fact]
    public void ThisIsMe_AsksToConfirmWithTheAthletesDetails()
    {
        // Arrange
        Register(linked: false, [], []);
        IRenderedComponent<MeetRequestCard> cut = PickClaimable();

        // Act
        cut.Find(".meet-claim-claim").Click();

        // Assert
        cut.Find("#meet-claim-dialog-title").TextContent.ShouldBe("Þetta er ég");
        cut.Find("#meet-claim-dialog-message").TextContent.ShouldBe("Sigríður Jónsdóttir, f. 1994, Stjarnan. KRAFT samþykkir beiðnina.");
    }

    [Fact]
    public void ThisIsMe_SendsTheClaim_AndShowsTheWaitingClaim()
    {
        // Arrange
        Register(linked: false, [], []);
        IRenderedComponent<MeetRequestCard> cut = PickClaimable();
        cut.Find(".meet-claim-claim").Click();

        // Act
        cut.Find("#meet-claim-dialog .btn-confirm").Click();

        // Assert
        cut.WaitForAssertion(() => _handler!.Claimed.ShouldBe(["/athletes/sigridur-jonsdottir/claims"]));
        cut.WaitForAssertion(() => cut.Find(".meet-request-card .claim-row-meta").TextContent.ShouldBe("Félagið þitt þarf fyrst að samþykkja að þú sért Sigríður Jónsdóttir."));
    }

    [Theory]
    [InlineData(HttpStatusCode.Conflict, "Ekki er hægt að senda beiðnina. Keppandinn er þegar tengdur notanda eða þú átt aðra beiðni.")]
    [InlineData(HttpStatusCode.InternalServerError, "Villa kom upp. Reyndu aftur síðar.")]
    public void ThisIsMe_Refused_SaysWhy(HttpStatusCode status, string message)
    {
        // Arrange
        Register(linked: false, [], []);
        _handler!.ClaimAnswer = status;
        IRenderedComponent<MeetRequestCard> cut = PickClaimable();
        cut.Find(".meet-claim-claim").Click();

        // Act
        cut.Find("#meet-claim-dialog .btn-confirm").Click();

        // Assert
        cut.WaitForAssertion(() => cut.Find("#meet-claim-dialog .confirm-dialog-error").TextContent.ShouldBe(message));
    }

    [Theory]
    [InlineData(true, "Félagið þitt þarf fyrst að samþykkja að þú sért Sigríður Jónsdóttir.")]
    [InlineData(false, "KRAFT þarf fyrst að samþykkja að þú sért Sigríður Jónsdóttir.")]
    public void WaitingClaim_SaysWhoMustApprove_WithALinkToTheAthlete(bool waitsOnClub, string text)
    {
        // Arrange
        Register(linked: false, [], [], waitingClaim: new CurrentUserClaim("sigridur-jonsdottir", "Sigríður Jónsdóttir", waitsOnClub));

        // Act
        IRenderedComponent<MeetRequestCard> cut = Render(OpenMeet());

        // Assert
        cut.WaitForAssertion(() => cut.Find(".meet-request-card .claim-row-meta").TextContent.ShouldBe(text));
        cut.Find(".meet-request-card .claim-row-title").TextContent.ShouldBe("Viltu keppa?");
        cut.Find(".meet-request-card .claim-row-meta a").GetAttribute("href").ShouldBe("/athletes/sigridur-jonsdottir");
        cut.FindAll(".meet-claim-search-input").ShouldBeEmpty();
    }

    [Fact]
    public void WaitingClaim_ShowsNoCard_WhenRegistrationIsClosed()
    {
        // Arrange
        Register(linked: false, [], [], waitingClaim: new CurrentUserClaim("sigridur-jonsdottir", "Sigríður Jónsdóttir", true));

        // Act
        IRenderedComponent<MeetRequestCard> cut = Render();

        // Assert
        cut.WaitForAssertion(() => _handler!.Requested.ShouldContain("/users/me"));
        cut.FindAll(".meet-request-card").ShouldBeEmpty();
    }

    public void Dispose()
    {
        _context.Dispose();
        _handler?.Dispose();
    }

    private static RequestableMeet Requestable(IReadOnlyList<string> refusals, bool hasKennitala = true) =>
        new(
            MeetSlug,
            "Íslandsmeistaramót unglinga",
            StartDate,
            IsChampionship: true,
            MeetAgeGroups.None,
            AnswerBy,
            "Stjarnan",
            hasKennitala,
            refusals,
            new DateOnly(2026, 12, 1),
            new DateOnly(2026, 11, 6),
            refusals.Count == 0 ? [new NominationAgeCategoryOption("open", "Opinn flokkur", [new(3, "63"), new(4, "69")])] : []);

    private static RequestableMeet TwoCategoryRequestable(int suggested) => Requestable([]) with
    {
        Options =
        [
            new NominationAgeCategoryOption("junior", "Unglingaflokkur", [new(3, "63"), new(4, "69"), new(5, "47")]),
            new NominationAgeCategoryOption("open", "Opinn flokkur", [new(3, "63"), new(4, "69")]),
        ],
        SuggestedWeightCategoryId = suggested,
        SuggestedFromMeetOn = new DateOnly(2026, 3, 14),
    };

    private static MyRegistration Mine(MyRegistrationStatus status) =>
        new(
            MeetSlug,
            "Íslandsmeistaramót unglinga",
            StartDate,
            MeetAgeGroups.None,
            "Opinn flokkur",
            "69",
            status,
            null,
            [],
            new DateOnly(2020, 1, 1),
            new DateOnly(2026, 11, 6),
            7,
            AnswerBy,
            null,
            "open",
            4,
            status == MyRegistrationStatus.Waiting ? [new NominationAgeCategoryOption("open", "Opinn flokkur", [new(3, "63"), new(4, "69")])] : []);

    private static MeetDetails OpenMeet() => ClubRegistrationBarTests.Meet() with { IsRegistrationOpen = true };

    private IRenderedComponent<MeetRequestCard> Render(MeetDetails? meet = null) =>
        _context.Render<MeetRequestCard>(parameters => parameters.Add(p => p.Meet, meet ?? ClubRegistrationBarTests.Meet()));

    private IRenderedComponent<MeetRequestCard> SearchFor(string query)
    {
        IRenderedComponent<MeetRequestCard> cut = Render(OpenMeet());
        cut.WaitForAssertion(() => cut.Find(".meet-claim-search-input"));
        cut.Find(".meet-claim-search-input").Input(query);
        cut.WaitForAssertion(() => cut.FindAll(".meet-claim-result").ShouldNotBeEmpty());
        return cut;
    }

    private IRenderedComponent<MeetRequestCard> PickClaimable()
    {
        IRenderedComponent<MeetRequestCard> cut = SearchFor("si");
        cut.FindAll(".meet-claim-result")[0].Click();
        cut.WaitForAssertion(() => cut.Find(".meet-claim-claim"));
        return cut;
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void Register(bool linked, IReadOnlyList<MyRegistration> mine, IReadOnlyList<RequestableMeet> requestable, bool signedIn = true, CurrentUserClaim? waitingClaim = null)
    {
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        _handler = new RequestHandler(linked, mine, requestable) { WaitingClaim = waitingClaim };
        _context.Services.AddSingleton(new HttpClient(_handler) { BaseAddress = new Uri("http://localhost") });
        _context.Services.AddScoped<MyAthleteState>();
        BunitAuthorizationContext authorization = _context.AddAuthorization();

        if (signedIn)
        {
            authorization.SetAuthorized("sigga");
        }
    }

    private sealed class RequestHandler(bool linked, IReadOnlyList<MyRegistration> mine, IReadOnlyList<RequestableMeet> requestable) : HttpMessageHandler
    {
        private static readonly List<AthleteSummary> Found =
        [
            new("sigridur-jonsdottir", "Sigríður Jónsdóttir", 1994, "f", [], 3, "Stjarnan", true),
            new(null, "Sigrún án slóðar", 1990, "f", [], 0, "Stjarnan", false),
            new("sigurdur-palsson", "Sigurður Pálsson", null, "m", [], 1, "Ármann", true),
        ];

        private readonly List<string> _requested = [];
        private readonly List<string> _claimed = [];

        private readonly List<string> _deleted = [];
        private readonly List<RequestNominationCommand> _sent = [];
        private readonly List<(string Path, ChangeNominationRequestCommand Command)> _changed = [];

        internal CurrentUserClaim? WaitingClaim { get; set; }

        internal bool SearchFails { get; set; }

        internal AthleteClaimOffer ClaimOffer { get; set; } = AthleteClaimOffer.CanClaim;

        internal HttpStatusCode ClaimAnswer { get; set; } = HttpStatusCode.OK;

        internal IReadOnlyList<string> Claimed
        {
            get
            {
                lock (_claimed)
                {
                    return [.. _claimed];
                }
            }
        }

        internal HttpResponseMessage? ChangeAnswer { get; set; }

        internal IReadOnlyList<(string Path, ChangeNominationRequestCommand Command)> Changed
        {
            get
            {
                lock (_changed)
                {
                    return [.. _changed];
                }
            }
        }

        internal IReadOnlyList<string> Requested
        {
            get
            {
                lock (_requested)
                {
                    return [.. _requested];
                }
            }
        }

        internal IReadOnlyList<string> Deleted
        {
            get
            {
                lock (_deleted)
                {
                    return [.. _deleted];
                }
            }
        }

        internal IReadOnlyList<RequestNominationCommand> Sent
        {
            get
            {
                lock (_sent)
                {
                    return [.. _sent];
                }
            }
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string path = request.RequestUri!.PathAndQuery;

            if (request.Method == HttpMethod.Delete)
            {
                lock (_deleted)
                {
                    _deleted.Add(path);
                }

                return new HttpResponseMessage(HttpStatusCode.NoContent);
            }

            if (request.Method == HttpMethod.Put)
            {
                ChangeNominationRequestCommand? change = await request.Content!.ReadFromJsonAsync<ChangeNominationRequestCommand>(cancellationToken);

                lock (_changed)
                {
                    _changed.Add((path, change!));
                }

                return ChangeAnswer ?? new HttpResponseMessage(HttpStatusCode.NoContent);
            }

            if (request.Method == HttpMethod.Post && path.StartsWith("/athletes/", StringComparison.Ordinal))
            {
                lock (_claimed)
                {
                    _claimed.Add(path);
                }

                if (ClaimAnswer == HttpStatusCode.OK)
                {
                    WaitingClaim = new CurrentUserClaim("sigridur-jonsdottir", "Sigríður Jónsdóttir", WaitsOnClub: true);
                    return new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new AthleteClaimState(AthleteClaimOffer.Waiting, 5, new DateTime(2026, 12, 25, 12, 0, 0, DateTimeKind.Utc))) };
                }

                return new HttpResponseMessage(ClaimAnswer);
            }

            if (request.Method == HttpMethod.Post)
            {
                RequestNominationCommand? command = await request.Content!.ReadFromJsonAsync<RequestNominationCommand>(cancellationToken);

                lock (_sent)
                {
                    _sent.Add(command!);
                }

                return new HttpResponseMessage(HttpStatusCode.Created) { Content = JsonContent.Create(new CreatedNomination(8)) };
            }

            lock (_requested)
            {
                _requested.Add(path);
            }

            if (SearchFails && path.StartsWith("/athletes?", StringComparison.Ordinal))
            {
                return new HttpResponseMessage(HttpStatusCode.InternalServerError);
            }

            object body = path switch
            {
                "/users/me" => new CurrentUser(linked ? new CurrentUserAthlete("sigga", "Sigríður Jónsdóttir") : null, null, WaitingClaim),
                _ when path.StartsWith("/athletes?search=", StringComparison.Ordinal) => Found,
                _ when path.EndsWith("/claim", StringComparison.Ordinal) => new AthleteClaimState(ClaimOffer, null, null),
                "/users/me/nominations" => mine,
                "/users/me/nominations/requestable" => requestable,
                _ => throw new InvalidOperationException(path),
            };
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(body) };
        }
    }
}
