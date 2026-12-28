using System.Net;
using System.Net.Http.Json;

using Bunit;
using Bunit.TestDoubles;

using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.Contracts.Users;
using KRAFT.Results.Web.Client.Features.Meets.Registrations;
using KRAFT.Results.Web.Client.Features.Users.MyAthlete;

using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Meets.Registrations;

public sealed class ClubRegistrationBarTests : IDisposable
{
    private const string MeetSlug = "islandsmot-unglinga";
    private static readonly CurrentUserClub Stjarnan = new("stjarnan", "Stjarnan");
    private static readonly DateOnly StartDate = new(2027, 2, 6);

    private readonly BunitContext _context = new();
    private BarHandler? _handler;

    [Theory]
    [InlineData(NominationWindow.Open, 2, "Stjarnan: 2 skráðir", "Skráningu lýkur 16.01.2027")]
    [InlineData(NominationWindow.Closed, 21, "Stjarnan: 21 skráður", "Skráningu lauk 16.01.2027")]
    public void ShowsClubsCountDeadlineAndLink_FromOpeningUntilMeetStarts(NominationWindow window, int registered, string title, string meta)
    {
        // Arrange
        Register(Stjarnan, Nominations(window, registered, canWithdraw: true));

        // Act
        IRenderedComponent<ClubRegistrationBar> cut = Render(Meet());

        // Assert
        cut.WaitForAssertion(() => cut.Find(".club-registration-bar .claim-row-title").TextContent.ShouldBe(title));
        cut.Find(".club-registration-bar .claim-row-meta").TextContent.ShouldBe(meta);
        AngleSharp.Dom.IElement link = cut.Find(".club-registration-bar a.claim-btn--primary");
        link.TextContent.ShouldBe("Skrá keppendur");
        link.GetAttribute("href").ShouldBe($"/meets/{MeetSlug}/registrations");
        _handler!.Requested.ShouldContain($"/meets/{MeetSlug}/nominations?club=stjarnan");
    }

    [Theory]
    [InlineData(NominationWindow.NotOpenYet, true)]
    [InlineData(NominationWindow.Closed, false)]
    public void ShowsNothing_BeforeOpeningOrOnceMeetHasStarted(NominationWindow window, bool canWithdraw)
    {
        // Arrange
        Register(Stjarnan, Nominations(window, 2, canWithdraw));

        // Act
        IRenderedComponent<ClubRegistrationBar> cut = Render(Meet());

        // Assert
        cut.WaitForAssertion(() => _handler!.Requested.ShouldContain($"/meets/{MeetSlug}/nominations?club=stjarnan"));
        cut.FindAll(".club-registration-bar").ShouldBeEmpty();
    }

    [Fact]
    public void ShowsNothing_ToUserWhoAdministersNoClub()
    {
        // Arrange
        Register(administeredClub: null, Nominations(NominationWindow.Open, 2, canWithdraw: true));

        // Act
        IRenderedComponent<ClubRegistrationBar> cut = Render(Meet());

        // Assert
        cut.WaitForAssertion(() => _handler!.Requested.ShouldContain("/users/me"));
        cut.FindAll(".club-registration-bar").ShouldBeEmpty();
        _handler!.Requested.ShouldNotContain(r => r.Contains("/nominations", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void ShowsNothing_OnMeetThatTakesNoRegistrations(bool hasOpeningDay, bool isInternational)
    {
        // Arrange
        Register(Stjarnan, Nominations(NominationWindow.Open, 2, canWithdraw: true));
        MeetDetails meet = Meet() with
        {
            RegistrationOpensOn = hasOpeningDay ? new DateOnly(2027, 1, 6) : null,
            IsInternational = isInternational,
        };

        // Act
        IRenderedComponent<ClubRegistrationBar> cut = Render(meet);

        // Assert
        cut.WaitForAssertion(() => _handler!.Requested.ShouldContain("/users/me"));
        cut.FindAll(".club-registration-bar").ShouldBeEmpty();
        _handler!.Requested.ShouldNotContain(r => r.Contains("/nominations", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(NominationWindow.Open, "Skráningu lýkur 16.01.2027")]
    [InlineData(NominationWindow.Closed, "Skráningu lauk 16.01.2027")]
    public void GlobalAdmin_SeesEveryClubsCount_AtAnyDate(NominationWindow window, string meta)
    {
        // Arrange
        Register(Stjarnan, Nominations(NominationWindow.Open, 2, canWithdraw: true), All(window, registered: 31));

        // Act
        IRenderedComponent<ClubRegistrationBar> cut = Render(Meet());

        // Assert
        cut.WaitForAssertion(() => cut.Find(".club-registration-bar .claim-row-title").TextContent.ShouldBe("Öll félög: 31 skráður"));
        cut.Find(".club-registration-bar .claim-row-meta").TextContent.ShouldBe(meta);
        AngleSharp.Dom.IElement link = cut.Find(".club-registration-bar a");
        link.TextContent.ShouldBe("Sýsla með skráningar");
        link.GetAttribute("href").ShouldBe($"/meets/{MeetSlug}/registrations");
        _handler!.Requested.ShouldNotContain(r => r.Contains("?club=", StringComparison.Ordinal));
    }

    [Fact]
    public void GlobalAdmin_SeesNothing_OnMeetThatTakesNoRegistrations()
    {
        // Arrange
        Register(null, Nominations(NominationWindow.Open, 2, canWithdraw: true), All(NominationWindow.NotTaken, registered: 0));

        // Act
        IRenderedComponent<ClubRegistrationBar> cut = Render(Meet() with { RegistrationOpensOn = null });

        // Assert
        cut.WaitForAssertion(() => _handler!.Requested.ShouldContain("/users/me"));
        cut.FindAll(".club-registration-bar").ShouldBeEmpty();
        _handler!.Requested.ShouldNotContain(r => r.Contains("/nominations", StringComparison.Ordinal));
    }

    public void Dispose()
    {
        _context.Dispose();
        _handler?.Dispose();
    }

    internal static MeetDetails Meet() =>
        new(
            MeetId: 1,
            Title: "Íslandsmeistaramót unglinga",
            Slug: MeetSlug,
            Location: "Garðabær",
            Text: string.Empty,
            StartDate: StartDate,
            EndDate: null,
            Type: "Kraftlyftingar",
            MeetTypeId: 1,
            ResultMode: "Standard",
            CalculatePlaces: true,
            IsInTeamCompetition: false,
            ShowBodyWeight: true,
            PublishedInCalendar: true,
            PublishedResults: false,
            RecordsPossible: false,
            IsClassic: true,
            ShowTeamPoints: false,
            Disciplines: [],
            PhotoCount: 0,
            IsUpcoming: true,
            IsInternational: false,
            RegistrationOpensOn: new DateOnly(2027, 1, 6),
            IsChampionship: true,
            AgeGroups: MeetAgeGroups.None,
            IsRegistrationOpen: false,
            ShowsRegistrations: false,
            IsOngoing: false);

    private static MeetNominations Nominations(NominationWindow window, int registered, bool canWithdraw) =>
        new(
            MeetSlug,
            "Íslandsmeistaramót unglinga",
            StartDate,
            IsChampionship: true,
            MeetAgeGroups.None,
            new DateOnly(2027, 1, 6),
            RegistrationDeadlines.For(StartDate),
            window,
            canWithdraw,
            "stjarnan",
            "Stjarnan",
            [.. Enumerable.Range(1, registered).Select(i => new RegisteredLifter(i, $"l{i}", $"Lifter {i}", 2005, "open", "Opinn flokkur", 3, "63", CanChange: true, HasParticipation: false, [], new NominationMarks(false, false, false, [], null, StartDate, false)))],
            [],
            [],
            []);

    private static AllMeetNominations All(NominationWindow window, int registered) =>
        new(
            MeetSlug,
            "Íslandsmeistaramót unglinga",
            StartDate,
            IsChampionship: true,
            MeetAgeGroups.None,
            new DateOnly(2027, 1, 6),
            RegistrationDeadlines.For(StartDate),
            window,
            CanRegister: false,
            [.. Enumerable.Range(1, registered).Select(Lifter)],
            []);

    private static AdminRegisteredLifter Lifter(int i) =>
        new(i, $"l{i}", $"Lifter {i}", "Stjarnan", "open", "Opinn flokkur", 3, "63", null, CanChange: true, [], new NominationMarks(false, false, false, [], null, StartDate, false));

    private IRenderedComponent<ClubRegistrationBar> Render(MeetDetails meet) =>
        _context.Render<ClubRegistrationBar>(parameters => parameters.Add(p => p.Meet, meet));

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void Register(CurrentUserClub? administeredClub, MeetNominations nominations, AllMeetNominations? all = null)
    {
        _handler = new BarHandler(administeredClub, nominations, all);
        _context.Services.AddSingleton(new HttpClient(_handler) { BaseAddress = new Uri("http://localhost") });
        _context.Services.AddScoped<MyAthleteState>();
        BunitAuthorizationContext authorization = _context.AddAuthorization().SetAuthorized("anna");

        if (all is not null)
        {
            authorization.SetRoles("Admin");
        }
    }

    private sealed class BarHandler(CurrentUserClub? administeredClub, MeetNominations nominations, AllMeetNominations? all) : HttpMessageHandler
    {
        private readonly List<string> _requested = [];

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

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string path = request.RequestUri!.PathAndQuery;

            lock (_requested)
            {
                _requested.Add(path);
            }

            object body = path switch
            {
                "/users/me" => new CurrentUser(null, administeredClub, null),
                _ when path.EndsWith("/nominations/all", StringComparison.Ordinal) => all!,
                _ => nominations,
            };
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(body) });
        }
    }
}
