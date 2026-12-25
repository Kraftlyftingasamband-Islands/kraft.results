using System.Net;
using System.Net.Http.Json;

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
    public void ListsMeetRequestsWaitingOnKraft_WithALinkToTheRegistrationPage()
    {
        // Arrange
        Register(meetRequests:
        [
            new WaitingNominationRequest(
                5,
                "islandsmot-bekkpressa",
                "Íslandsmeistaramót í bekkpressu",
                new DateOnly(2027, 2, 27),
                "tinna",
                "Tinna Þórsdóttir",
                "Opinn flokkur",
                "63",
                "Ármann",
                new DateOnly(2027, 2, 6)),
        ]);

        // Act
        IRenderedComponent<ClaimsPage> cut = _context.Render<ClaimsPage>();

        // Assert
        cut.WaitForAssertion(() => cut.Find("#bida-kraft-list .waiting-meet-request"));
        cut.Find("#bida-kraft-list .waiting-meet-request .claim-row-meta").TextContent
            .ShouldBe("Skráning á mót · Íslandsmeistaramót í bekkpressu, 27.02.2027 · Opinn flokkur · 63 kg · Ármann · Rennur út 06.02.2027");
        AngleSharp.Dom.IElement link = cut.Find(".waiting-meet-request-view");
        link.TextContent.ShouldBe("Skoða");
        link.GetAttribute("href").ShouldBe("/meets/islandsmot-bekkpressa/registrations");
        cut.Find(".claims-heading .claim-pill").TextContent.ShouldBe("1");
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

    public void Dispose()
    {
        _context.Dispose();
        _handler?.Dispose();
    }

    private static WaitingAthleteClaim Waiting(int id, string user, string email, int? year, string? club, int claimants, bool waitsOnClub = false) =>
        new(id, user, email, "sigridur-jonsdottir", "Sigríður Jónsdóttir", year, club, RequestedOn, claimants, waitsOnClub);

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

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void Register(
        List<WaitingAthleteClaim>? waiting = null,
        List<AnsweredAthleteClaim>? answered = null,
        HttpStatusCode answerStatus = HttpStatusCode.NoContent,
        string? answerErrorCode = null,
        List<WaitingNominationRequest>? meetRequests = null)
    {
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        _handler = new ClaimsHandler(waiting ?? [], answered ?? [], answerStatus, answerErrorCode, meetRequests ?? []);
        _context.Services.AddSingleton(new HttpClient(_handler) { BaseAddress = new Uri("http://localhost") });
        _context.Services.AddScoped<MyAthleteState>();
        _context.Services.AddSingleton<TimeProvider>(new ManualTimeProvider());
        _context.Services.AddScoped<WaitingRequestsState>();
        _context.AddAuthorization().SetAuthorized("admin").SetRoles("Admin");
    }

    // Answering a claim takes it off the waiting list, as the API does, unless the API refuses it with an
    // error code that leaves the claim waiting.
    private sealed class ClaimsHandler(
        List<WaitingAthleteClaim> waiting,
        List<AnsweredAthleteClaim> answered,
        HttpStatusCode answerStatus,
        string? answerErrorCode,
        List<WaitingNominationRequest> meetRequests)
        : HttpMessageHandler
    {
        private const int PageSize = 20;
        private readonly List<string> _posted = [];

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

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string path = request.RequestUri!.AbsolutePath;

            if (request.Method == HttpMethod.Post)
            {
                lock (_posted)
                {
                    _posted.Add(path);
                }

                if (answerErrorCode is not null)
                {
                    return Task.FromResult(new HttpResponseMessage(answerStatus)
                    {
                        Content = JsonContent.Create(new ErrorResponse(answerErrorCode, "error")),
                    });
                }

                waiting.Clear();
                return Task.FromResult(new HttpResponseMessage(answerStatus));
            }

            if (path == "/users/me")
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new CurrentUser(null, null)) });
            }

            if (path == "/users/me/waiting-requests")
            {
                WaitingRequestCount kraft = new(waiting.Count + meetRequests.Count, null);
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new WaitingRequestCounts(null, kraft)) });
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
    }
}
