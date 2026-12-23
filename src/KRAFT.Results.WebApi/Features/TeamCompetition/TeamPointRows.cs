using KRAFT.Results.WebApi.Features.Participations;

using Microsoft.EntityFrameworkCore;

using static KRAFT.Results.WebApi.Features.TeamCompetition.TeamStandingsBuilder;

namespace KRAFT.Results.WebApi.Features.TeamCompetition;

internal static class TeamPointRows
{
    // The team points that count toward the team competition standings of the given years,
    // for every club. Unpublished meets stay out (DOMAIN.md § PublishedResults vs. having results).
    internal static Task<List<TeamPointRow>> ForYearsAsync(
        ResultsDbContext dbContext,
        IReadOnlyCollection<int> years,
        CancellationToken cancellationToken) =>
        ToRows(Counting(dbContext).Where(p => years.Contains(p.Meet.StartDate.Year)))
            .ToListAsync(cancellationToken);

    internal static Task<List<TeamPointRow>> FromYearAsync(
        ResultsDbContext dbContext,
        int firstYear,
        CancellationToken cancellationToken) =>
        ToRows(Counting(dbContext).Where(p => p.Meet.StartDate.Year >= firstYear))
            .ToListAsync(cancellationToken);

    internal static Task<int?> LatestYearAsync(ResultsDbContext dbContext, CancellationToken cancellationToken) =>
        Counting(dbContext).MaxAsync(p => (int?)p.Meet.StartDate.Year, cancellationToken);

    private static IQueryable<Participation> Counting(ResultsDbContext dbContext) =>
        dbContext.Set<Participation>()
            .Where(p => !p.Disqualified)
            .Where(p => p.Meet.IsInTeamCompetition)
            .Where(p => p.Meet.PublishedResults)
            .Where(p => p.ClubId != null)
            .Where(p => p.TeamPoints != null && p.TeamPoints > 0);

    private static IQueryable<TeamPointRow> ToRows(IQueryable<Participation> participations) =>
        participations.Select(p => new TeamPointRow(
            p.ClubId!.Value,
            p.Club!.Title,
            p.Club.TitleShort,
            p.Club.Slug,
            p.Club.LogoImageFilename,
            p.Athlete.Gender.Value,
            p.Meet.StartDate.Year,
            p.MeetId,
            p.TeamPoints!.Value));
}
