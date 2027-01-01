using System.Net;
using System.Net.Http.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Nominations;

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
    DateOnly? registrationOpensOn = null,
    bool isRegistrationOpen = false,
    bool showsRegistrations = false,
    List<MeetRegisteredLifter>? registeredLifters = null,
    List<AwaitingWeighInLifter>? awaitingWeighIn = null,
    MeetSchedule? schedule = null,
    MeetManagement? management = null) : HttpMessageHandler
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
        AgeGroups: ageGroups,
        IsRegistrationOpen: isRegistrationOpen,
        ShowsRegistrations: showsRegistrations,
        IsOngoing: false);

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

        // Without registered lifters of its own, the list holds the participations, as the API answers for an
        // upcoming meet that takes no registrations.
        if (path.EndsWith("/registered-lifters", StringComparison.OrdinalIgnoreCase))
        {
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(registeredLifters ?? [.. participations.Select(ToRegisteredLifter)]),
            };
        }

        if (path.EndsWith("/nominations/awaiting-weigh-in", StringComparison.OrdinalIgnoreCase))
        {
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(awaitingWeighIn ?? []),
            };
        }

        // Without a schedule the API answers 404, as it does for a visitor before the schedule is published.
        if (path.EndsWith("/schedule", StringComparison.OrdinalIgnoreCase))
        {
            return schedule is null
                ? new HttpResponseMessage(HttpStatusCode.NotFound)
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(schedule) };
        }

        if (path.EndsWith("/management", StringComparison.OrdinalIgnoreCase))
        {
            return management is null
                ? new HttpResponseMessage(HttpStatusCode.NotFound)
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(management) };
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

    private static MeetRegisteredLifter ToRegisteredLifter(MeetParticipation participation) =>
        new(
            participation.Athlete,
            participation.AthleteSlug,
            participation.Gender,
            participation.YearOfBirth,
            participation.AgeCategory,
            participation.AgeCategorySlug,
            participation.WeightCategory,
            participation.WeightCategoryMaxWeight,
            participation.Club,
            participation.ClubLogoImageFilename,
            participation.Country,
            null);
}
