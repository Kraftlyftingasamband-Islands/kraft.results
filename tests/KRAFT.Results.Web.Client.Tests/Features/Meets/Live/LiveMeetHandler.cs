using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Countries;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Web.Client.Tests.Features.Users.WaitingRequests;

namespace KRAFT.Results.Web.Client.Tests.Features.Meets.Live;

// Answers the meet endpoints for "live-meet" from state the test changes, and opens an event stream the test pushes
// events into for each request to "/meets/live-meet/stream". Each client names itself in the ClientHeader header.
internal sealed class LiveMeetHandler : HttpMessageHandler
{
    internal const string Slug = "live-meet";
    internal const string ClientHeader = "X-Test-Client";

    private readonly ConcurrentQueue<PushStream> _streams = new();
    private readonly ConcurrentQueue<(string Client, string Path)> _requests = new();

    internal MeetDetails Meet { get; set; } = OngoingMeet();

    internal List<MeetParticipation> Participations { get; set; } = [Lifter(1, "Anna Record", squat: 140m)];

    // The client that reads the participations without body weights, as the API answers a signed-out visitor.
    internal string? WithholdsBodyWeightFrom { get; set; }

    internal HttpStatusCode StreamStatus { get; set; } = HttpStatusCode.OK;

    internal IReadOnlyList<PushStream> Streams => [.. _streams];

    internal PushStream Latest => Streams[^1];

    internal static MeetDetails OngoingMeet() =>
        new(
            MeetId: 7,
            Title: "Live Meet",
            Slug: Slug,
            Location: "Reykjavík",
            Text: string.Empty,
            StartDate: new DateOnly(2026, 12, 26),
            EndDate: null,
            Type: "Kraftlyftingar",
            MeetTypeId: 1,
            ResultMode: "Standard",
            CalculatePlaces: true,
            IsInTeamCompetition: false,
            ShowBodyWeight: true,
            PublishedInCalendar: true,
            PublishedResults: true,
            RecordsPossible: false,
            IsClassic: true,
            ShowTeamPoints: false,
            Disciplines: [Discipline.Squat, Discipline.Bench, Discipline.Deadlift],
            PhotoCount: 0,
            IsUpcoming: false,
            IsInternational: false,
            RegistrationOpensOn: null,
            IsChampionship: false,
            AgeGroups: MeetAgeGroups.None,
            IsRegistrationOpen: false,
            ShowsRegistrations: false,
            IsOngoing: true);

    internal static MeetParticipation Lifter(int participationId, string name, decimal squat, string gender = "Konur") =>
        new(
            ParticipationId: participationId,
            MeetId: 7,
            Rank: participationId,
            Athlete: name,
            AthleteSlug: name.ToLowerInvariant().Replace(' ', '-'),
            Gender: gender,
            YearOfBirth: 1995,
            AgeCategory: "Opinn flokkur",
            AgeCategorySlug: "open",
            WeightCategory: "63",
            Club: string.Empty,
            ClubSlug: string.Empty,
            ClubLogoImageFilename: null,
            Country: new ParticipationCountry("ISL", "IS", "Ísland"),
            BodyWeight: 62.5m,
            Total: squat,
            IpfPoints: 0m,
            Disqualified: false,
            Attempts: [new MeetAttempt(Discipline.Squat, 1, squat, true)])
        {
            WeightCategoryMaxWeight = 63m,
        };

    internal int StreamsAsked(string client) => Reads(client, $"/meets/{Slug}/stream");

    internal int Reads(string client, string path) => _requests.Count(r => r.Client == client && r.Path == path);

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        string path = request.RequestUri!.AbsolutePath;
        string client = request.Headers.TryGetValues(ClientHeader, out IEnumerable<string>? values) ? values.Single() : string.Empty;
        _requests.Enqueue((client, path));

        if (path == $"/meets/{Slug}/stream")
        {
            if (StreamStatus != HttpStatusCode.OK)
            {
                return Task.FromResult(new HttpResponseMessage(StreamStatus));
            }

            PushStream stream = new();
            _streams.Enqueue(stream);
            StreamContent content = new(stream);
            content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("text/event-stream");
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
        }

        object? body = path switch
        {
            $"/meets/{Slug}" => Meet,
            $"/meets/{Slug}/participations" when client == WithholdsBodyWeightFrom => Participations.ConvertAll(p => p with { BodyWeight = null }),
            $"/meets/{Slug}/participations" => Participations,
            $"/meets/{Slug}/registered-lifters" => new List<MeetRegisteredLifter>(),
            _ => null,
        };

        return Task.FromResult(body is null
            ? new HttpResponseMessage(HttpStatusCode.NotFound)
            : new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(body, body.GetType()) });
    }
}
