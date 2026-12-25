using System.Net;
using System.Net.Http.Json;

using AngleSharp.Dom;

using Bunit;
using Bunit.TestDoubles;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Contracts.Claims;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.Contracts.Users;
using KRAFT.Results.Web.Client.Features.Athletes;
using KRAFT.Results.Web.Client.Features.Users.MyAthlete;
using KRAFT.Results.Web.Client.Features.Users.WaitingRequests;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Athletes;

public sealed class MyRegistrationsTests : IDisposable
{
    private const string Slug = "sigridur-jonsdottir";
    private const string MyRegistrationsPath = "/users/me/nominations";
    private const string RequestablePath = "/users/me/nominations/requestable";

    private static readonly AthleteDetails Athlete = new(
        Slug: Slug,
        Name: "Sigríður Jónsdóttir",
        YearOfBirth: 1994,
        Club: "Stjarnan",
        ClubSlug: "stjarnan",
        ClubShortTitle: "STJ",
        ClubLogoImageFilename: null,
        ProfileImageFilename: null,
        AgeCategory: "Opinn flokkur",
        LatestWeightCategory: "-69");

    private readonly BunitContext _context = new();
    private RegistrationsFlowHandler? _handler;

    [Fact]
    public void ShowsSection_OnUsersOwnAthlete()
    {
        // Arrange
        Register(AthleteClaimState.Mine, isAdmin: false, [Registration()]);

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".my-registrations h2").TextContent.ShouldBe("Mínar skráningar"));
    }

    [Fact]
    public void PlacesSection_RightAfterTopCard()
    {
        // Arrange
        Register(AthleteClaimState.Mine, isAdmin: false, [Registration()]);

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".my-registrations"));
        cut.Find(".my-registrations").PreviousElementSibling!.ClassList.ShouldContain("hero");
    }

    [Fact]
    public void MarksAnswersSeen_OnceTheSectionHasLoaded()
    {
        // Arrange
        Register(AthleteClaimState.Mine, isAdmin: false, [Registration()]);
        _handler!.Answers = [Answer(UnseenAnswerKind.Registered)];

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => _handler.AnswersSeenPosted.ShouldBe(1));
    }

    [Fact]
    public void MarksNothingSeen_WhenNoAnswerWaits()
    {
        // Arrange
        Register(AthleteClaimState.Mine, isAdmin: false, [Registration()]);

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => _handler!.RequestedPaths.ShouldContain("/users/me/waiting-requests"));
        cut.WaitForAssertion(() => cut.Find(".my-registrations"));
        _handler!.AnswersSeenPosted.ShouldBe(0);
    }

    [Fact]
    public void MarksARejectedClaimSeen_WhenTheClaimedAthletesPageOpens()
    {
        // Arrange
        Register(AthleteClaimState.CanClaim, isAdmin: false, []);
        _handler!.Answers = [Answer(UnseenAnswerKind.ClaimRejected)];

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => _handler.AnswersSeenPosted.ShouldBe(1));
    }

    [Fact]
    public void LeavesARejectedClaimUnseen_OnAnotherAthletesPage()
    {
        // Arrange
        Register(AthleteClaimState.CanClaim, isAdmin: false, []);
        _handler!.Answers = [Answer(UnseenAnswerKind.ClaimRejected) with { AthleteSlug = "someone-else" }];

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => _handler.RequestedPaths.ShouldContain("/users/me/waiting-requests"));
        cut.WaitForAssertion(() => cut.Find(".hero"));
        _handler.AnswersSeenPosted.ShouldBe(0);
    }

    [Fact]
    public void ShowsNoSectionAndAsksNothing_OnAnotherAthlete()
    {
        // Arrange
        Register(AthleteClaimState.CanClaim, isAdmin: false, [Registration()]);

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => _handler!.RequestedPaths.ShouldContain($"/athletes/{Slug}/claim"));
        cut.WaitForAssertion(() => cut.Find("h1").TextContent.ShouldContain("Sigríður"));
        cut.FindAll(".my-registrations").ShouldBeEmpty();
        _handler!.RequestedPaths.ShouldNotContain(MyRegistrationsPath);
    }

    [Fact]
    public void ShowsNoSection_ToGlobalAdminOnAnotherAthlete()
    {
        // Arrange
        Register(AthleteClaimState.NotOffered, isAdmin: true, [Registration()]);

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".kennitala-card"));
        cut.FindAll(".my-registrations").ShouldBeEmpty();
        _handler!.RequestedPaths.ShouldNotContain(MyRegistrationsPath);
    }

    [Fact]
    public void ShowsSection_ToGlobalAdminOnOwnAthlete()
    {
        // Arrange
        Register(AthleteClaimState.Mine, isAdmin: true, []);

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".my-registrations h2").TextContent.ShouldBe("Mínar skráningar"));
    }

    [Fact]
    public void HidesSection_AfterNotMe()
    {
        // Arrange
        Register(AthleteClaimState.Mine, isAdmin: false, [Registration()]);
        IRenderedComponent<AthleteDetailsPage> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".my-registrations"));
        cut.Find(".not-me-action button").Click();

        // Act
        cut.Find("#not-me-dialog .btn-confirm").Click();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".athlete-claim"));
        cut.FindAll(".my-registrations").ShouldBeEmpty();
    }

    [Fact]
    public void ShowsWaitingRequest_WithTheLastDayAndWithdraw()
    {
        // Arrange
        Register(AthleteClaimState.Mine, isAdmin: false, [Registration() with { Status = MyRegistrationStatus.Waiting }]);

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".my-registration-status").TextContent.ShouldBe("Bíður samþykkis félags"));
        cut.Find(".my-registration-note").TextContent.Trim().ShouldBe("félagið þarf að svara í síðasta lagi 27.02.2027");
        cut.FindAll(".my-registration .claim-actions button").Select(b => b.TextContent).ShouldBe(["Breyta", "Draga til baka"]);
    }

    [Fact]
    public void OffersNoChange_OnARegistration()
    {
        // Arrange
        Register(AthleteClaimState.Mine, isAdmin: false, [Registration()]);

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".my-registration-status").TextContent.ShouldBe("Skráð"));
        cut.FindAll(".my-registration-change").ShouldBeEmpty();
    }

    [Fact]
    public void Change_OpensTheDialogWithTheRequestedClasses_AndSendsTheChange()
    {
        // Arrange
        Register(AthleteClaimState.Mine, isAdmin: false, [WaitingRegistration()]);
        IRenderedComponent<AthleteDetailsPage> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".my-registration-change"));
        cut.Find(".my-registration-change").Click();
        cut.Find("#request-nomination-dialog-title").TextContent.ShouldBe("Breyta beiðni");
        cut.Find("#request-nomination-dialog-weight").GetAttribute("value").ShouldBe("4");

        // Act
        cut.Find("#request-nomination-dialog-weight").Change("3");
        cut.Find("#request-nomination-dialog form").Submit();

        // Assert
        cut.WaitForAssertion(() => _handler!.Changes.ShouldBe(["/meets/bikarmeistaramot/nominations/requests/1 {\"ageCategorySlug\":\"open\",\"weightCategoryId\":3}"]));
    }

    [Fact]
    public void ShowsLapsedRequest_WithoutClassOrButton()
    {
        // Arrange
        Register(AthleteClaimState.Mine, isAdmin: false, [Registration() with { Status = MyRegistrationStatus.Lapsed }]);

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".my-registration-status").TextContent.ShouldBe("Rann út"));
        cut.Find(".my-registration-note").TextContent.Trim().ShouldBe("félagið svaraði ekki í síðasta lagi 27.02.2027");
        cut.FindAll(".my-registration-class").ShouldBeEmpty();
        cut.FindAll(".my-registration .claim-actions button").ShouldBeEmpty();
    }

    [Fact]
    public void ShowsDeclinedRequest_WithReasonAndAskAgain_WhileOpen()
    {
        // Arrange
        Register(
            AthleteClaimState.Mine,
            isAdmin: false,
            [Registration() with { Status = MyRegistrationStatus.Declined, DeclineReason = "Of seint" }],
            [Requestable("bikarmeistaramot", [])]);

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".my-registration-status").TextContent.ShouldBe("Hafnað"));
        cut.Find(".my-registration-note").TextContent.Trim().ShouldBe("Of seint");
        cut.Find(".my-registration-ask").TextContent.ShouldBe("Óska eftir skráningu");
    }

    [Fact]
    public void ListsOpenMeet_WithAskButton()
    {
        // Arrange
        Register(AthleteClaimState.Mine, isAdmin: false, [], [Requestable("vormot", [])]);

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".my-registration-open").TextContent.ShouldBe("Skráning er opin til 20.03.2027"));
        cut.Find(".my-registration-ask").TextContent.ShouldBe("Óska eftir skráningu");
        cut.FindAll(".my-registrations-none").ShouldBeEmpty();
    }

    [Fact]
    public void AskDialog_PrefillsTheClassOfTheLatestRecentResult()
    {
        // Arrange
        Register(AthleteClaimState.Mine, isAdmin: false, [], [Requestable("vormot", []) with { SuggestedWeightCategoryId = 3, SuggestedFromMeetOn = new DateOnly(2026, 3, 14) }]);
        IRenderedComponent<AthleteDetailsPage> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".my-registration-ask"));

        // Act
        cut.Find(".my-registration-ask").Click();

        // Assert
        cut.Find("#request-nomination-dialog-weight").GetAttribute("value").ShouldBe("3");
        cut.Find(".request-nomination-suggested").TextContent.ShouldBe("Úr síðasta mótinu þínu, 14.03.2026.");
    }

    [Fact]
    public void ListsOpenMeet_WithTheReason_WhenTheLifterCannotCompete()
    {
        // Arrange
        Register(AthleteClaimState.Mine, isAdmin: false, [], [Requestable("vormot", [ErrorCodes.NominationsAthleteBanned])]);

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".my-registration-refusal").TextContent.ShouldBe("Þú ert í keppnisbanni á mótsdegi."));
        cut.FindAll(".my-registration-ask").ShouldBeEmpty();
    }

    [Fact]
    public void ShowsEmptyMessage_WithoutRegistrations()
    {
        // Arrange
        Register(AthleteClaimState.Mine, isAdmin: false, []);

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".my-registrations-none").TextContent.ShouldBe("Engar skráningar"));
        cut.FindAll(".my-registration").ShouldBeEmpty();
    }

    [Fact]
    public void ShowsActiveRegistration_WithDateClassAndRegisteredMark()
    {
        // Arrange
        Register(AthleteClaimState.Mine, isAdmin: false, [Registration()]);

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".my-registration"));
        IElement row = cut.Find(".my-registration");
        row.QuerySelector(".my-registration-day")!.TextContent.ShouldBe("20");
        row.QuerySelector(".my-registration-month")!.TextContent.ShouldBe("mar.");
        row.QuerySelector("time")!.GetAttribute("datetime").ShouldBe("2027-03-20");
        row.QuerySelector(".claim-row-title a")!.TextContent.ShouldBe("Bikarmeistaramót");
        row.QuerySelector(".claim-row-title a")!.GetAttribute("href").ShouldBe("/meets/bikarmeistaramot");
        row.QuerySelector(".my-registration-class")!.TextContent.ShouldBe("Opinn flokkur · 69 kg");
        row.QuerySelector(".my-registration-status")!.TextContent.ShouldBe("Skráð");
        row.QuerySelector(".my-registration-note")!.TextContent.Trim().ShouldBe("hafðu samband við félagið til að breyta");
        row.QuerySelectorAll("button").ShouldBeEmpty();
    }

    [Fact]
    public void ShowsIneligibilityWithReason_OnActiveRegistration()
    {
        // Arrange
        MyRegistration banned = Registration() with
        {
            Ineligibility = [ErrorCodes.NominationsAthleteBanned, ErrorCodes.NominationsMembershipTooShort],
            JoinedOn = new DateOnly(2027, 1, 10),
            MemberRequiredFrom = new DateOnly(2026, 12, 20),
        };
        Register(AthleteClaimState.Mine, isAdmin: false, [banned]);

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".my-registration-ineligible"));
        cut.Find(".my-registration-ineligible").TextContent.ShouldBe("Ekki lengur hlutgengur");
        cut.Find(".my-registration-ineligibility").TextContent.Trim()
            .ShouldBe("Í keppnisbanni á mótsdegi. · Byrjaði í félagi 10.01.2027. Þarf að hafa verið í félagi frá 20.12.2026.");
        cut.Find(".my-registration-status").TextContent.ShouldBe("Skráð");
    }

    [Fact]
    public void ShowsRemovalByKraft_WithReason()
    {
        // Arrange
        MyRegistration removed = Registration() with { Status = MyRegistrationStatus.RemovedByKraft, RemovalReason = "Greiddi ekki" };
        Register(AthleteClaimState.Mine, isAdmin: false, [removed]);

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".my-registration-status"));
        cut.Find(".my-registration-status").TextContent.ShouldBe("Fjarlægð af KRAFT");
        cut.Find(".my-registration-note").TextContent.Trim().ShouldBe("Greiddi ekki");
        cut.Find(".my-registration").ClassList.ShouldContain("my-registration--off");
    }

    [Fact]
    public void ShowsWithdrawalByClub()
    {
        // Arrange
        MyRegistration withdrawn = Registration() with { Status = MyRegistrationStatus.WithdrawnByClub };
        Register(AthleteClaimState.Mine, isAdmin: false, [withdrawn]);

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".my-registration-status"));
        cut.Find(".my-registration-status").TextContent.ShouldBe("Afturkölluð af félagi");
        cut.FindAll(".my-registration-note").ShouldBeEmpty();
        cut.Find(".my-registration-class").TextContent.ShouldBe("Opinn flokkur · 69 kg");
    }

    [Fact]
    public void ListsRegistrations_InOrderReceived()
    {
        // Arrange
        MyRegistration second = Registration() with { MeetSlug = "islandsmot", MeetTitle = "Íslandsmót", StartDate = new DateOnly(2027, 4, 10) };
        Register(AthleteClaimState.Mine, isAdmin: false, [Registration(), second]);

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".my-registration").Count.ShouldBe(2));
        cut.FindAll(".my-registration .claim-row-title a").Select(a => a.TextContent).ShouldBe(["Bikarmeistaramót", "Íslandsmót"]);
    }

    public void Dispose()
    {
        _context.Dispose();
        _handler?.Dispose();
    }

    private static MyRegistration Registration() => new(
        MeetSlug: "bikarmeistaramot",
        MeetTitle: "Bikarmeistaramót",
        StartDate: new DateOnly(2027, 3, 20),
        AgeGroups: MeetAgeGroups.None,
        AgeCategory: "Opinn flokkur",
        WeightCategory: "69",
        Status: MyRegistrationStatus.Registered,
        RemovalReason: null,
        Ineligibility: [],
        JoinedOn: new DateOnly(2020, 1, 1),
        MemberRequiredFrom: new DateOnly(2027, 2, 20),
        NominationId: 1,
        AnswerBy: new DateOnly(2027, 2, 27),
        DeclineReason: null,
        AgeCategorySlug: "open",
        WeightCategoryId: 4,
        Options: []);

    private static MyRegistration WaitingRegistration() => Registration() with
    {
        Status = MyRegistrationStatus.Waiting,
        Options = [new NominationAgeCategoryOption("open", "Opinn flokkur", [new(3, "63"), new(4, "69")])],
    };

    private static RequestableMeet Requestable(string slug, IReadOnlyList<string> refusals) => new(
        MeetSlug: slug,
        MeetTitle: "Vormót",
        StartDate: new DateOnly(2027, 4, 10),
        IsChampionship: false,
        AgeGroups: MeetAgeGroups.None,
        AnswerBy: new DateOnly(2027, 3, 20),
        ClubTitle: "Stjarnan",
        HasKennitala: true,
        Refusals: refusals,
        JoinedOn: new DateOnly(2020, 1, 1),
        MemberRequiredFrom: new DateOnly(2027, 3, 10),
        Options: refusals.Count == 0 ? [new NominationAgeCategoryOption("open", "Opinn flokkur", [new(3, "63")])] : []);

    private static UnseenAnswer Answer(UnseenAnswerKind kind) =>
        new(kind, "bikar-2027", "Bikarmeistaramót", new DateOnly(2027, 3, 20), "Opinn flokkur", "69", null, null, Slug, "Sigríður Jónsdóttir");

    private IRenderedComponent<AthleteDetailsPage> Render() =>
        _context.Render<AthleteDetailsPage>(parameters => parameters.Add(p => p.Slug, Slug));

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void Register(AthleteClaimState state, bool isAdmin, IReadOnlyList<MyRegistration> registrations, IReadOnlyList<RequestableMeet>? requestable = null)
    {
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        _handler = new RegistrationsFlowHandler(state, registrations, requestable ?? []);
        _context.Services.AddSingleton(new HttpClient(_handler) { BaseAddress = new Uri("http://localhost") });
        _context.Services.AddSingleton<IConfiguration>(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ImageBaseUrl"] = "https://example.com" })
            .Build());
        _context.Services.AddSingleton<TimeProvider>(new ManualTimeProvider());
        _context.Services.AddScoped<MyAthleteState>();
        _context.Services.AddScoped<WaitingRequestsState>();
        BunitAuthorizationContext authorization = _context.AddAuthorization();
        authorization.SetAuthorized("sigga");

        if (isAdmin)
        {
            authorization.SetRoles("Admin");
        }
    }

    private sealed class RegistrationsFlowHandler(AthleteClaimState state, IReadOnlyList<MyRegistration> registrations, IReadOnlyList<RequestableMeet> requestable) : HttpMessageHandler
    {
        private readonly List<string> _requestedPaths = [];
        private readonly List<string> _changes = [];
        private AthleteClaimState _state = state;
        private int _answersSeenPosted;

        internal IReadOnlyList<UnseenAnswer> Answers { get; set; } = [];

        internal int AnswersSeenPosted => Volatile.Read(ref _answersSeenPosted);

        internal IReadOnlyList<string> RequestedPaths
        {
            get
            {
                lock (_requestedPaths)
                {
                    return [.. _requestedPaths];
                }
            }
        }

        internal IReadOnlyList<string> Changes
        {
            get
            {
                lock (_changes)
                {
                    return [.. _changes];
                }
            }
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string path = request.RequestUri?.AbsolutePath ?? string.Empty;

            lock (_requestedPaths)
            {
                _requestedPaths.Add(path);
            }

            if (request.Method == HttpMethod.Put && path.StartsWith("/meets/", StringComparison.Ordinal))
            {
                string body = await request.Content!.ReadAsStringAsync(cancellationToken);

                lock (_changes)
                {
                    _changes.Add($"{path} {body}");
                }

                return new HttpResponseMessage(HttpStatusCode.NoContent);
            }

            HttpResponseMessage response = (request.Method.Method, path) switch
            {
                ("POST", "/users/me/athlete/undo") => Undo(),
                ("POST", "/users/me/answers-seen") => AnswersSeen(),
                ("GET", "/users/me/waiting-requests") => Ok(new WaitingRequestCounts(null, null, string.Empty, Answers)),
                ("GET", MyRegistrationsPath) => Ok(registrations),
                ("GET", RequestablePath) => Ok(requestable),
                ("GET", "/users/me") => Ok(new CurrentUser(null, null, null)),
                (_, _) when path.EndsWith("/kennitala", StringComparison.Ordinal) => Ok(new AthleteKennitala(null)),
                (_, _) when path.EndsWith("/claim", StringComparison.Ordinal) => Ok(_state),
                (_, _) when path.EndsWith("/records", StringComparison.Ordinal)
                    || path.EndsWith("/personalbests", StringComparison.Ordinal)
                    || path.EndsWith("/participations", StringComparison.Ordinal)
                    || path.EndsWith("/clubhistory", StringComparison.Ordinal)
                    || path.EndsWith("/entries", StringComparison.Ordinal)
                    || path.EndsWith("/options", StringComparison.Ordinal) => Ok(Array.Empty<object>()),
                _ => Ok(Athlete),
            };

            return response;
        }

        private static HttpResponseMessage Ok<T>(T body) => new(HttpStatusCode.OK) { Content = JsonContent.Create(body) };

        private HttpResponseMessage AnswersSeen()
        {
            Interlocked.Increment(ref _answersSeenPosted);
            Answers = [];
            return new HttpResponseMessage(HttpStatusCode.NoContent);
        }

        private HttpResponseMessage Undo()
        {
            _state = AthleteClaimState.CanClaim;
            return new HttpResponseMessage(HttpStatusCode.NoContent);
        }
    }
}
