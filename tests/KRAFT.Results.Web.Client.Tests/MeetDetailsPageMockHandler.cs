using System.Net;
using System.Net.Http.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Meets;

namespace KRAFT.Results.Web.Client.Tests;

internal sealed class MeetDetailsPageMockHandler(
    List<MeetParticipation> participations,
    bool calculatePlaces = false,
    bool delay = false,
    int photoCount = 0,
    DateOnly? startDate = null,
    DateOnly? endDate = null,
    bool publishedResults = true,
    bool isUpcoming = false,
    MeetTeamPointsResponse? teamPoints = null,
    bool isClassic = true,
    bool isInternational = false,
    bool showBodyWeight = true,
    string resultMode = "Standard",
    MeetAgeGroups ageGroups = MeetAgeGroups.None,
    DateOnly? registrationOpensOn = null) : HttpMessageHandler
{
    private readonly MeetDetails _meet = new(
        MeetId: 1,
        Title: "Test Meet",
        Slug: "test-meet",
        Location: "Reykjavík",
        Text: string.Empty,
        StartDate: startDate ?? new DateOnly(2024, 3, 15),
        EndDate: endDate,
        Type: "Powerlifting",
        MeetTypeId: 1,
        ResultMode: resultMode,
        CalculatePlaces: calculatePlaces,
        IsInTeamCompetition: false,
        ShowBodyWeight: showBodyWeight,
        PublishedInCalendar: true,
        PublishedResults: publishedResults,
        RecordsPossible: false,
        IsClassic: isClassic,
        ShowTeamPoints: teamPoints is not null,
        Disciplines: [Discipline.Squat, Discipline.Bench, Discipline.Deadlift],
        PhotoCount: photoCount,
        IsUpcoming: isUpcoming,
        IsInternational: isInternational,
        RegistrationOpensOn: registrationOpensOn,
        IsChampionship: false,
        AgeGroups: ageGroups);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (delay)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
        }

        string path = request.RequestUri?.AbsolutePath ?? string.Empty;

        if (path.Equals("/teams/options", StringComparison.OrdinalIgnoreCase))
        {
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(Array.Empty<object>()),
            };
        }

        if (path.EndsWith("/participations", StringComparison.OrdinalIgnoreCase))
        {
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(participations),
            };
        }

        if (path.EndsWith("/team-points", StringComparison.OrdinalIgnoreCase))
        {
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(teamPoints),
            };
        }

        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = JsonContent.Create(_meet),
        };
    }
}
