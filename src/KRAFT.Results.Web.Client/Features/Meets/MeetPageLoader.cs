using System.Net.Http.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.TeamCompetition;
using KRAFT.Results.Web.Client.Components;

namespace KRAFT.Results.Web.Client.Features.Meets;

// Reads what the meet page shows. The page reads with the viewer's own client; the live feed reads the visitor's
// view for every viewer who is not an admin.
internal static class MeetPageLoader
{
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

        if (meet.ShowsRegistrations || meet.IsUpcoming)
        {
            IReadOnlyList<MeetRegisteredLifter> lifters = await ReadRegisteredLiftersAsync(httpClient, slug);

            if (lifters.Count > 0)
            {
                return RegistrationsPage(meet, MeetPageState.Registrations, lifters, showUnpublishedNotice);
            }

            if (meet.IsUpcoming)
            {
                return MessagePage(meet, MeetPageState.Upcoming, showUnpublishedNotice);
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
            return MessagePage(meet, state, showUnpublishedNotice);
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
            showUnpublishedNotice);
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
            NavLinks = [new SectionNav.SectionNavLink("Skráðir keppendur", "#skradir")],
        };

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
