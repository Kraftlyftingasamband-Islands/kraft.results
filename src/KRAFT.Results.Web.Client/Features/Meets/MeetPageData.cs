using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.TeamCompetition;
using KRAFT.Results.Web.Client.Components;

namespace KRAFT.Results.Web.Client.Features.Meets;

internal sealed record MeetPageData(
    MeetDetails Meet,
    IReadOnlyList<MeetParticipation> Participations,
    IReadOnlyList<MeetRegisteredLifter> RegisteredLifters,
    Dictionary<Discipline, bool> IncludedDisciplines,
    bool ShowIpfPoints,
    bool ShowClubs,
    bool ShowIpfPointLeaders,
    MeetTeamPointsResponse? TeamPointsResponse,
    bool ShowTeamStandings,
    bool IsPreGenderSplit,
    IReadOnlyList<SectionNav.SectionNavLink> NavLinks,
    MeetPageState State,
    bool ShowUnpublishedNotice,
    MeetSchedule? Schedule = null);
