using System.Net.Http.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.TeamCompetition;
using KRAFT.Results.Web.Client.Components;

namespace KRAFT.Results.Web.Client.Features.Meets;

// Reads what the meet page shows. The page reads with the viewer's own client; the live feed reads the visitor's
// view for every viewer who is neither an admin nor a meet operator.
internal static class MeetPageLoader
{
    private static readonly SectionNav.SectionNavLink RegisteredLiftersLink = new("Skráðir keppendur", "#skradir");
    private static readonly SectionNav.SectionNavLink ScheduleLink = new("Dagskrá", "#dagskra");

    internal static async Task<MeetPageData?> LoadAsync(HttpClient httpClient, string slug, bool isAdmin)
    {
        MeetDetails? meet = await httpClient.GetFromJsonAsync<MeetDetails>($"/meets/{slug}");

        if (meet is null)
        {
            return null;
        }

        bool showUnpublishedNotice = isAdmin && !meet.PublishedResults;

        if (meet.IsRegistrationOpen && isAdmin)
        {
            IReadOnlyList<MeetRegisteredLifter> registered = await ReadRegisteredLiftersAsync(httpClient, slug);

            // A meet open for registration has no results yet, so the unpublished notice would add nothing.
            return registered.Count > 0
                ? RegistrationsPage(meet, MeetPageState.RegistrationOpenForAdmin, registered, showUnpublishedNotice: false)
                : MessagePage(meet, MeetPageState.RegistrationOpenForAdmin, showUnpublishedNotice: false);
        }

        if (meet.IsRegistrationOpen)
        {
            return MessagePage(meet, MeetPageState.RegistrationOpen, showUnpublishedNotice);
        }

        MeetSchedule? schedule = meet.IsInternational ? null : await ReadPublishedScheduleAsync(httpClient, slug);

        if (meet.ShowsRegistrations || meet.IsUpcoming)
        {
            IReadOnlyList<MeetRegisteredLifter> lifters = await ReadRegisteredLiftersAsync(httpClient, slug);

            if (lifters.Count > 0)
            {
                return RegistrationsPage(meet, MeetPageState.Registrations, lifters, showUnpublishedNotice) with
                {
                    Schedule = schedule,
                    NavLinks = [schedule is null ? RegisteredLiftersLink : ScheduleLink],
                };
            }

            if (meet.IsUpcoming)
            {
                return MessagePage(meet, MeetPageState.Upcoming, showUnpublishedNotice) with { Schedule = schedule };
            }
        }

        Task<IReadOnlyList<MeetParticipation>?> participationsTask =
            httpClient.GetFromJsonAsync<IReadOnlyList<MeetParticipation>>($"/meets/{slug}/participations");
        Task<MeetTeamPointsResponse?>? teamPointsTask = meet.ShowTeamPoints
            ? httpClient.GetFromJsonAsync<MeetTeamPointsResponse>($"/meets/{slug}/team-points")
            : null;

        await Task.WhenAll(participationsTask, teamPointsTask ?? Task.CompletedTask);

        IReadOnlyList<MeetParticipation> participations = await participationsTask ?? [];

        MeetPageState state = DetermineState(meet, participations.Count > 0, isAdmin);

        if (state != MeetPageState.Results)
        {
            return MessagePage(meet, state, showUnpublishedNotice) with { Schedule = schedule };
        }

        Dictionary<Discipline, bool> attemptWeights = participations
            .SelectMany(p => p.Attempts)
            .GroupBy(a => a.Discipline)
            .ToDictionary(g => g.Key, g => g.Any(a => a.Weight > 0));

        Dictionary<Discipline, bool> includedDisciplines = meet.Disciplines
            .ToDictionary(d => d, d => attemptWeights.GetValueOrDefault(d, false));

        bool showIpfPoints = participations.Any(x => x.IpfPoints > 0);
        bool showClubs = participations.Any(p => !string.IsNullOrWhiteSpace(p.Club));
        bool showIpfPointLeaders = meet.CalculatePlaces && showIpfPoints;

        MeetTeamPointsResponse? teamPointsResponse = null;
        bool showTeamStandings = false;
        bool isPreGenderSplit = false;

        if (meet.ShowTeamPoints)
        {
            teamPointsResponse = await teamPointsTask!;
            showTeamStandings = teamPointsResponse is not null
                && (teamPointsResponse.Women.Count > 0
                    || teamPointsResponse.Men.Count > 0
                    || teamPointsResponse.Combined.Count > 0);
            isPreGenderSplit = meet.StartDate.Year < 2015;
        }

        List<SectionNav.SectionNavLink> navLinks = [];
        navLinks.Add(new SectionNav.SectionNavLink("Úrslit", "#urslit"));
        if (showTeamStandings)
        {
            navLinks.Add(new SectionNav.SectionNavLink("Liðakeppni", "#lidakeppni"));
        }

        if (schedule is not null)
        {
            navLinks.Add(ScheduleLink);
        }

        return new MeetPageData(
            meet,
            participations,
            [],
            includedDisciplines,
            showIpfPoints,
            showClubs,
            showIpfPointLeaders,
            teamPointsResponse,
            showTeamStandings,
            isPreGenderSplit,
            navLinks,
            state,
            showUnpublishedNotice,
            schedule);
    }

    private static MeetPageData MessagePage(MeetDetails meet, MeetPageState state, bool showUnpublishedNotice) =>
        new(
            meet,
            [],
            [],
            [],
            ShowIpfPoints: false,
            ShowClubs: false,
            ShowIpfPointLeaders: false,
            TeamPointsResponse: null,
            ShowTeamStandings: false,
            IsPreGenderSplit: false,
            [],
            state,
            showUnpublishedNotice);

    private static MeetPageData RegistrationsPage(
        MeetDetails meet,
        MeetPageState state,
        IReadOnlyList<MeetRegisteredLifter> lifters,
        bool showUnpublishedNotice) =>
        MessagePage(meet, state, showUnpublishedNotice) with
        {
            RegisteredLifters = lifters,
            NavLinks = [RegisteredLiftersLink],
        };

    // DOMAIN.md § Schedule: an operator or admin also reads an unpublished schedule, which the meet page never shows.
    // A schedule without groups has no times to show. The schedule only adds to the page, so an unreadable one is left out.
    private static async Task<MeetSchedule?> ReadPublishedScheduleAsync(HttpClient httpClient, string slug)
    {
        using HttpResponseMessage response = await httpClient.GetAsync(new Uri($"/meets/{slug}/schedule", UriKind.Relative));

        if (!response.IsSuccessStatusCode)
        {
            return null;
        }

        try
        {
            MeetSchedule? schedule = await response.Content.ReadFromJsonAsync<MeetSchedule>();

            return schedule is { PublishedAt: not null, Sessions.Count: > 0 } ? schedule : null;
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }

    private static async Task<IReadOnlyList<MeetRegisteredLifter>> ReadRegisteredLiftersAsync(HttpClient httpClient, string slug) =>
        await httpClient.GetFromJsonAsync<IReadOnlyList<MeetRegisteredLifter>>($"/meets/{slug}/registered-lifters") ?? [];

    // For a meet past its start date without registered lifters to list. Unpublished wins over "no results",
    // so a visitor never learns more about an unpublished meet than its date.
    private static MeetPageState DetermineState(MeetDetails meet, bool hasParticipants, bool isAdmin)
    {
        if (!meet.PublishedResults && !isAdmin)
        {
            return MeetPageState.Unpublished;
        }

        return hasParticipants ? MeetPageState.Results : MeetPageState.NoResults;
    }
}
