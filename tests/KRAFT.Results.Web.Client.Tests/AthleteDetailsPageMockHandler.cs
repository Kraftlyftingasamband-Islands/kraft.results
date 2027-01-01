using System.Net;
using System.Net.Http.Json;

using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Contracts.Claims;
using KRAFT.Results.Contracts.Clubs;

namespace KRAFT.Results.Web.Client.Tests;

internal sealed class AthleteDetailsPageMockHandler(
    List<AthleteRecord> records,
    List<AthletePersonalBest> personalBests,
    List<AthleteParticipation> participations,
    bool delay = false,
    AthleteDetails? athlete = null,
    List<AthleteClubHistoryEntry>? clubHistory = null,
    List<AthleteClubHistoryEntryDetails>? adminClubHistory = null,
    List<ClubOption>? clubOptions = null,
    AthleteDetails? athleteAfterClubHistoryChange = null) : HttpMessageHandler
{
    private static readonly AthleteDetails DefaultAthlete = new(
        Slug: "test-athlete",
        Name: "Test Athlete",
        YearOfBirth: 1990,
        Club: "Test Club",
        ClubSlug: "test-club",
        ClubShortTitle: "TCL",
        ClubLogoImageFilename: "default-club-logo.png",
        ProfileImageFilename: null,
        AgeCategory: "Opinn flokkur",
        LatestWeightCategory: "-83");

    private int _requestCount;
    private bool _clubHistoryChanged;

    internal int RequestCount => Volatile.Read(ref _requestCount);

    private AthleteDetails ResolvedAthlete =>
        _clubHistoryChanged && athleteAfterClubHistoryChange is not null
            ? athleteAfterClubHistoryChange
            : athlete ?? DefaultAthlete;

    internal static AthleteDetails AthleteWithPhoto(string filename) =>
        DefaultAthlete with { ProfileImageFilename = filename };

    internal static AthleteDetails AthleteWithClubLogo(string logoFilename) =>
        DefaultAthlete with { ClubLogoImageFilename = logoFilename };

    internal static AthleteDetails AthleteWithClubNoLogo() =>
        DefaultAthlete with { ClubLogoImageFilename = null, ClubShortTitle = "KSV" };

    internal static AthleteDetails AthleteWithClubButNoSlug() =>
        DefaultAthlete with { ClubSlug = null };

    internal static AthleteDetails AthleteWithNoClub() =>
        DefaultAthlete with
        {
            Club = null,
            ClubSlug = null,
            ClubShortTitle = null,
            ClubLogoImageFilename = null,
        };

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _requestCount);

        if (delay)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
        }

        string path = request.RequestUri?.AbsolutePath ?? string.Empty;

        HttpResponseMessage response;

        if (request.Method == HttpMethod.Post && path.EndsWith("/clubhistory", StringComparison.OrdinalIgnoreCase))
        {
            _clubHistoryChanged = true;
            response = new(HttpStatusCode.Created);
        }
        else if (path.EndsWith("/claim", StringComparison.OrdinalIgnoreCase))
        {
            response = new(HttpStatusCode.OK) { Content = JsonContent.Create(AthleteClaimState.NotOffered) };
        }
        else if (path.EndsWith("/records", StringComparison.OrdinalIgnoreCase))
        {
            response = new(HttpStatusCode.OK) { Content = JsonContent.Create(records) };
        }
        else if (path.EndsWith("/personalbests", StringComparison.OrdinalIgnoreCase))
        {
            response = new(HttpStatusCode.OK) { Content = JsonContent.Create(personalBests) };
        }
        else if (path.EndsWith("/participations", StringComparison.OrdinalIgnoreCase))
        {
            response = new(HttpStatusCode.OK) { Content = JsonContent.Create(participations) };
        }
        else if (path.EndsWith("/clubhistory/entries", StringComparison.OrdinalIgnoreCase))
        {
            response = new(HttpStatusCode.OK) { Content = JsonContent.Create(adminClubHistory ?? []) };
        }
        else if (path.EndsWith("/bans", StringComparison.OrdinalIgnoreCase))
        {
            response = new(HttpStatusCode.OK) { Content = JsonContent.Create(Array.Empty<AthleteBan>()) };
        }
        else if (path.Equals("/teams/options", StringComparison.OrdinalIgnoreCase))
        {
            response = new(HttpStatusCode.OK) { Content = JsonContent.Create(clubOptions ?? []) };
        }
        else if (path.EndsWith("/clubhistory", StringComparison.OrdinalIgnoreCase))
        {
            response = new(HttpStatusCode.OK) { Content = JsonContent.Create(clubHistory ?? []) };
        }
        else
        {
            response = new(HttpStatusCode.OK) { Content = JsonContent.Create(ResolvedAthlete) };
        }

        return response;
    }
}
