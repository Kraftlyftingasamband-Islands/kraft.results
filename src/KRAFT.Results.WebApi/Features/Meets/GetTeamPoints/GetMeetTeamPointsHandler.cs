using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.TeamCompetition;
using KRAFT.Results.WebApi.Features.Participations;
using KRAFT.Results.WebApi.Features.TeamCompetition;
using KRAFT.Results.WebApi.Services;

using Microsoft.EntityFrameworkCore;

using static KRAFT.Results.WebApi.Features.TeamCompetition.TeamStandingsBuilder;

namespace KRAFT.Results.WebApi.Features.Meets.GetTeamPoints;

internal sealed class GetMeetTeamPointsHandler(ResultsDbContext dbContext, IHttpContextService httpContextService, TimeProvider timeProvider)
{
    public async Task<MeetTeamPointsResponse?> Handle(string slug, CancellationToken cancellationToken)
    {
        Meet? meet = await dbContext.Set<Meet>()
            .Where(m => m.Slug == slug)
            .FirstOrDefaultAsync(cancellationToken);

        if (meet is null)
        {
            return null;
        }

        int year = meet.StartDate.Year;
        bool isGenderSplit = year >= GenderSplitStartYear;
        int bestN = GetBestN(year);

        if (meet.WithholdsResultsFrom(httpContextService.IsInRole("Admin"), DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime)))
        {
            return new MeetTeamPointsResponse(isGenderSplit, [], [], []);
        }

        List<TeamPointRow> rows = await dbContext.Set<Participation>()
            .Where(p => p.Meet.Slug == slug)
            .Where(p => !p.Disqualified)
            .Where(p => p.ClubId != null)
            .Where(p => p.TeamPoints != null && p.TeamPoints > 0)
            .Select(p => new TeamPointRow(
                p.ClubId!.Value,
                p.Club!.Title,
                p.Club.TitleShort,
                p.Club.Slug,
                p.Club.LogoImageFilename,
                p.Athlete.Gender.Value,
                p.Meet.StartDate.Year,
                p.MeetId,
                p.TeamPoints!.Value))
            .ToListAsync(cancellationToken);

        if (isGenderSplit)
        {
            List<TeamCompetitionStanding> women = BuildStandings(
                rows.Where(r => r.Gender == "f"), bestN);

            List<TeamCompetitionStanding> men = BuildStandings(
                rows.Where(r => r.Gender == "m"), bestN);

            return new MeetTeamPointsResponse(true, women, men, []);
        }

        List<TeamCompetitionStanding> combined = BuildStandings(rows, bestN);
        return new MeetTeamPointsResponse(false, [], [], combined);
    }
}
