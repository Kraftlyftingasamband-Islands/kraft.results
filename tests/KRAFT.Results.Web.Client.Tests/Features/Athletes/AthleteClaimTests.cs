using System.Net;
using System.Net.Http.Json;

using Bunit;
using Bunit.TestDoubles;

using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Contracts.Claims;
using KRAFT.Results.Contracts.Users;
using KRAFT.Results.Web.Client.Features.Athletes;
using KRAFT.Results.Web.Client.Features.Users.MyAthlete;
using KRAFT.Results.Web.Client.Features.Users.WaitingRequests;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Athletes;

public sealed class AthleteClaimTests : IDisposable
{
    private const string Slug = "sigridur-jonsdottir";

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
    private ClaimFlowHandler? _handler;

    [Fact]
    public void OffersClaim_WhenSignedInUserCanClaim()
    {
        // Arrange
        Register(AthleteClaimState.CanClaim, signedIn: true);

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".athlete-claim .claim-row-title").TextContent.ShouldBe("Ert þetta þú?"));
        cut.Find(".athlete-claim button").TextContent.ShouldBe("Þetta er ég");
    }

    [Fact]
    public void NeverAsksForClaimState_WhenVisitor()
    {
        // Arrange
        Register(AthleteClaimState.CanClaim, signedIn: false);

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find("h1").TextContent.ShouldContain("Sigríður"));
        cut.FindAll(".athlete-claim").ShouldBeEmpty();
        _handler!.RequestedPaths.ShouldNotContain($"/athletes/{Slug}/claim");
    }

    [Fact]
    public void OffersNothing_WhenClaimIsNotOffered()
    {
        // Arrange
        Register(AthleteClaimState.NotOffered, signedIn: true);

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => _handler!.RequestedPaths.ShouldContain($"/athletes/{Slug}/claim"));
        cut.WaitForAssertion(() => cut.Find("h1").TextContent.ShouldContain("Sigríður"));
        cut.FindAll(".athlete-claim").ShouldBeEmpty();
        cut.FindAll(".not-me-action").ShouldBeEmpty();
    }

    [Fact]
    public void DialogNamesAthleteYearAndClub()
    {
        // Arrange
        Register(AthleteClaimState.CanClaim, signedIn: true);

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find("#claim-athlete-dialog-message").TextContent
            .ShouldBe("Sigríður Jónsdóttir, f. 1994, Stjarnan. KRAFT samþykkir beiðnina."));
        cut.Find("#claim-athlete-dialog-title").TextContent.ShouldBe("Þetta er ég");
        cut.Find("#claim-athlete-dialog .btn-confirm").TextContent.Trim().ShouldBe("Senda beiðni");
    }

    [Fact]
    public void DialogLeavesOutYearAndClub_WhenAthleteHasNone()
    {
        // Arrange
        Register(AthleteClaimState.CanClaim, signedIn: true, Athlete with { YearOfBirth = null, Club = null });

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find("#claim-athlete-dialog-message").TextContent
            .ShouldBe("Sigríður Jónsdóttir. KRAFT samþykkir beiðnina."));
    }

    [Fact]
    public void ShowsWaitingClaim_AfterSendingIt()
    {
        // Arrange
        Register(AthleteClaimState.CanClaim, signedIn: true);
        IRenderedComponent<AthleteDetailsPage> cut = Render();
        cut.WaitForAssertion(() => cut.Find("#claim-athlete-dialog .btn-confirm"));

        // Act
        cut.Find("#claim-athlete-dialog .btn-confirm").Click();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".athlete-claim .claim-pill").TextContent.ShouldBe("Bíður samþykkis"));
        _handler!.Posted.ShouldContain($"/athletes/{Slug}/claims");
        cut.Find(".athlete-claim .claim-row-title").TextContent.ShouldContain("Beiðni send 04.01.2027");
        cut.Find(".athlete-claim .claim-row-meta").TextContent.ShouldBe("KRAFT svarar.");
        cut.Find(".athlete-claim button").TextContent.ShouldBe("Draga til baka");
    }

    [Fact]
    public void OffersClaimAgain_AfterWithdrawing()
    {
        // Arrange
        Register(ClaimFlowHandler.WaitingState, signedIn: true);
        IRenderedComponent<AthleteDetailsPage> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".athlete-claim button").TextContent.ShouldBe("Draga til baka"));

        // Act
        cut.Find(".athlete-claim button").Click();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".athlete-claim button").TextContent.ShouldBe("Þetta er ég"));
        _handler!.Posted.ShouldContain($"/claims/{ClaimFlowHandler.WaitingClaimId}/withdraw");
    }

    [Fact]
    public void OffersNotMe_OnUsersOwnAthlete()
    {
        // Arrange
        Register(AthleteClaimState.Mine, signedIn: true);

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".not-me-action button").TextContent.ShouldBe("Þetta er ekki ég"));
        cut.FindAll(".athlete-claim").ShouldBeEmpty();
    }

    [Fact]
    public void EndsLinkAfterConfirming_NotMe()
    {
        // Arrange
        Register(AthleteClaimState.Mine, signedIn: true);
        IRenderedComponent<AthleteDetailsPage> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".not-me-action button"));
        cut.Find(".not-me-action button").Click();
        _handler!.Posted.ShouldBeEmpty();

        // Act
        cut.Find("#not-me-dialog .btn-confirm").Click();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".athlete-claim button").TextContent.ShouldBe("Þetta er ég"));
        _handler.Posted.ShouldContain("/users/me/athlete/undo");
        cut.FindAll(".not-me-action").ShouldBeEmpty();
    }

    public void Dispose()
    {
        _context.Dispose();
        _handler?.Dispose();
    }

    private IRenderedComponent<AthleteDetailsPage> Render() =>
        _context.Render<AthleteDetailsPage>(parameters => parameters.Add(p => p.Slug, Slug));

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void Register(AthleteClaimState state, bool signedIn, AthleteDetails? athlete = null)
    {
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        _handler = new ClaimFlowHandler(athlete ?? Athlete, state);
        _context.Services.AddSingleton(new HttpClient(_handler) { BaseAddress = new Uri("http://localhost") });
        _context.Services.AddSingleton<IConfiguration>(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ImageBaseUrl"] = "https://example.com" })
            .Build());
        _context.Services.AddSingleton<TimeProvider>(new ManualTimeProvider());
        _context.Services.AddScoped<MyAthleteState>();
        _context.Services.AddScoped<WaitingRequestsState>();
        BunitAuthorizationContext authorization = _context.AddAuthorization();

        if (signedIn)
        {
            authorization.SetAuthorized("sigga");
        }
    }

    private sealed class ClaimFlowHandler(AthleteDetails athlete, AthleteClaimState state) : HttpMessageHandler
    {
        internal const int WaitingClaimId = 7;

        internal static readonly AthleteClaimState WaitingState =
            AthleteClaimState.Waiting(WaitingClaimId, new DateTime(2027, 1, 4, 12, 0, 0, DateTimeKind.Utc));

        private readonly List<string> _requestedPaths = [];
        private readonly List<string> _posted = [];
        private AthleteClaimState _state = state;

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

        internal IReadOnlyList<string> Posted
        {
            get
            {
                lock (_requestedPaths)
                {
                    return [.. _posted];
                }
            }
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string path = request.RequestUri?.AbsolutePath ?? string.Empty;

            lock (_requestedPaths)
            {
                _requestedPaths.Add(path);

                if (request.Method == HttpMethod.Post)
                {
                    _posted.Add(path);
                }
            }

            HttpResponseMessage response = (request.Method.Method, path) switch
            {
                ("POST", _) when path.EndsWith("/claims", StringComparison.Ordinal) => Claim(),
                ("POST", _) when path.EndsWith("/withdraw", StringComparison.Ordinal) => NoContent(),
                ("POST", "/users/me/athlete/undo") => NoContent(),
                ("GET", "/users/me/nominations") => Ok(Array.Empty<object>()),
                ("GET", "/users/me/nominations/requestable") => Ok(Array.Empty<object>()),
                ("GET", "/users/me") => Ok(new CurrentUser(null, null, null)),
                (_, _) when path.EndsWith("/claim", StringComparison.Ordinal) => Ok(_state),
                (_, _) when path.EndsWith("/records", StringComparison.Ordinal)
                    || path.EndsWith("/personalbests", StringComparison.Ordinal)
                    || path.EndsWith("/participations", StringComparison.Ordinal)
                    || path.EndsWith("/clubhistory", StringComparison.Ordinal)
                    || path.EndsWith("/entries", StringComparison.Ordinal)
                    || path.EndsWith("/options", StringComparison.Ordinal) => Ok(Array.Empty<object>()),
                _ => Ok(athlete),
            };

            return Task.FromResult(response);
        }

        private static HttpResponseMessage Ok<T>(T body) => new(HttpStatusCode.OK) { Content = JsonContent.Create(body) };

        private HttpResponseMessage Claim()
        {
            _state = WaitingState;
            return Ok(_state);
        }

        private HttpResponseMessage NoContent()
        {
            _state = AthleteClaimState.CanClaim;
            return new HttpResponseMessage(HttpStatusCode.NoContent);
        }
    }
}
