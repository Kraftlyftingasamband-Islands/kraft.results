using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Dashboard;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Rankings;
using KRAFT.Results.Contracts.TeamCompetition;
using KRAFT.Results.WebApi.Enums;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.Features.Participations;
using KRAFT.Results.WebApi.Features.Records;
using KRAFT.Results.WebApi.Features.TeamCompetition;
using KRAFT.Results.WebApi.ValueObjects;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Dashboard.GetDashboard;

internal sealed class GetDashboardHandler(ResultsDbContext dbContext)
{
    private const int RecentMeetCount = 3;

    // The spotlight meet followed by the previous meets.
    private const int LatestMeetCount = 4;

    public async Task<DashboardSummary> Handle(CancellationToken cancellationToken)
    {
        DateTime today = DateTime.UtcNow.Date;
        DateOnly todayDate = DateOnly.FromDateTime(today);
        int currentYear = today.Year;

        bool currentYearHasEligibleMeet = await EligiblePastMeets(today)
            .AnyAsync(m => m.StartDate.Year == currentYear, cancellationToken);
        int seasonYear = ChooseSeasonYear(currentYear, currentYearHasEligibleMeet);

        DashboardSeasonStats stats = await GetSeasonStatsAsync(seasonYear, cancellationToken);

        List<MeetSummary> recentMeets = await ProjectMeetsAsync(
            EligiblePastMeets(today).Take(RecentMeetCount),
            todayDate,
            cancellationToken);

        List<MeetSummary> latestMeets = await ProjectMeetsAsync(
            EligiblePastMeets(today).Take(LatestMeetCount),
            todayDate,
            cancellationToken);

        DashboardSpotlight? spotlight = latestMeets.Count == 0
            ? null
            : await GetSpotlightAsync(latestMeets[0], cancellationToken);

        List<MeetSummary> previousMeets = latestMeets.Skip(1).ToList();

        List<MeetSummary> upcomingMeets = await ProjectMeetsAsync(
            dbContext.Set<Meet>()
                .Where(m => m.PublishedInCalendar)
                .Where(m => m.StartDate > today)
                .OrderBy(m => m.StartDate)
                .Take(3),
            todayDate,
            cancellationToken);

        List<RankingEntry> rankingsMen = await GetTopRankingsAsync("m", seasonYear, cancellationToken);
        List<RankingEntry> rankingsWomen = await GetTopRankingsAsync("f", seasonYear, cancellationToken);

        List<DashboardRecordEntry> recordsMen = await GetLatestRecordsAsync("m", cancellationToken);
        List<DashboardRecordEntry> recordsWomen = await GetLatestRecordsAsync("f", cancellationToken);

        (List<TeamCompetitionStanding> teamsMen, List<TeamCompetitionStanding> teamsWomen) =
            await GetTeamStandingsAsync(seasonYear, cancellationToken);

        return new DashboardSummary(
            stats,
            recentMeets,
            upcomingMeets,
            rankingsMen,
            rankingsWomen,
            recordsMen,
            recordsWomen,
            teamsMen,
            teamsWomen,
            seasonYear,
            spotlight,
            previousMeets);
    }

    internal static int ChooseSeasonYear(int currentYear, bool currentYearHasEligibleMeet) =>
        currentYearHasEligibleMeet ? currentYear : currentYear - 1;

    private static async Task<List<MeetSummary>> ProjectMeetsAsync(
        IQueryable<Meet> query,
        DateOnly today,
        CancellationToken cancellationToken)
    {
        List<MeetProjection> raw = await query
            .Select(m => new MeetProjection(
                m.Slug,
                m.Title,
                m.Location,
                DateOnly.FromDateTime(m.StartDate),
                m.Category,
                m.IsRaw,
                m.Participations.Count))
            .ToListAsync(cancellationToken);

        return raw
            .Select(m => m.ToMeetSummary(today))
            .ToList();
    }

    // DOMAIN.md § Dashboard eligibility for past meets.
    private IQueryable<Meet> EligiblePastMeets(DateTime today) =>
        dbContext.Set<Meet>()
            .Where(m => m.PublishedResults)
            .Where(m => m.StartDate <= today)
            .Where(m => m.Participations.Any(p => p.Attempts.Count > 0))
            .OrderByDescending(m => m.StartDate)
            .ThenByDescending(m => m.MeetId);

    private async Task<DashboardSpotlight> GetSpotlightAsync(MeetSummary meet, CancellationToken cancellationToken)
    {
        List<DashboardSpotlightSelection.BestLifterCandidate> candidates = await dbContext.Set<Participation>()
            .AsNoTracking()
            .Where(p => p.Meet.Slug == meet.Slug)
            .Where(p => !p.Disqualified && p.Total > 0)
            .Select(p => new DashboardSpotlightSelection.BestLifterCandidate(
                p.ParticipationId,
                p.Athlete.Firstname + " " + p.Athlete.Lastname,
                p.Athlete.Slug,
                p.Athlete.Gender,
                p.WeightCategory.Title,
                p.AgeCategory.Slug,
                p.AgeCategory.Title,
                p.Weight.Value,
                p.Total,
                p.Benchpress,
                p.Meet.Category,
                p.Meet.IsRaw,
                p.Disqualified))
            .ToListAsync(cancellationToken);

        List<DashboardSpotlightSelection.MeetRecordRow> records = await dbContext.Set<Record>()
            .AsNoTracking()
            .Where(MeetRecordFilter.SetAtMeet)
            .Where(r => r.Attempt!.Participation.Meet.Slug == meet.Slug)
            .Select(r => new DashboardSpotlightSelection.MeetRecordRow(
                r.Attempt!.Participation.Athlete.Firstname + " " + r.Attempt.Participation.Athlete.Lastname,
                r.Attempt.Participation.Athlete.Slug,
                r.RecordCategoryId))
            .ToListAsync(cancellationToken);

        (int recordHolderCount, List<DashboardRecordHolder> recordHolders) =
            DashboardSpotlightSelection.BuildRecordHolders(records);

        return new DashboardSpotlight(
            meet,
            DashboardSpotlightSelection.PickBestLifter(candidates, Gender.Male),
            DashboardSpotlightSelection.PickBestLifter(candidates, Gender.Female),
            recordHolderCount,
            recordHolders);
    }

    private async Task<DashboardSeasonStats> GetSeasonStatsAsync(int year, CancellationToken cancellationToken)
    {
        int meets = await dbContext.Set<Meet>()
            .Where(m => m.PublishedResults && m.StartDate.Year == year)
            .CountAsync(cancellationToken);

        int athletes = await dbContext.Set<Participation>()
            .Where(p => p.Meet.PublishedResults && p.Meet.StartDate.Year == year)
            .Where(p => !p.Disqualified && p.Total > 0)
            .Select(p => p.AthleteId)
            .Distinct()
            .CountAsync(cancellationToken);

        int records = await dbContext.Set<Record>()
            .Where(r => r.AttemptId != null)
            .Where(r => r.IsCurrent)
            .Where(r => r.Date.Year == year)
            .CountAsync(cancellationToken);

        int clubs = await dbContext.Set<Participation>()
            .Where(p => p.Meet.PublishedResults && p.Meet.StartDate.Year == year && p.ClubId != null)
            .Select(p => p.ClubId)
            .Distinct()
            .CountAsync(cancellationToken);

        return new DashboardSeasonStats(meets, athletes, records, clubs);
    }

    private async Task<List<RankingEntry>> GetTopRankingsAsync(
        string gender, int year, CancellationToken cancellationToken)
    {
        List<RawRankingRow> rows = await dbContext.Set<Participation>()
            .Where(p => !p.Disqualified)
            .Where(p => p.Athlete.Country == Country.Iceland)
            .Where(p => p.Meet.IsRaw)
            .Where(p => p.Meet.Category == MeetCategory.Powerlifting)
            .Where(p => p.Meet.StartDate.Year == year)
            .Where(p => p.Total > 0)
            .Where(p => p.Athlete.Gender == Gender.Parse(gender))
            .Select(p => new RawRankingRow(
                p.AthleteId,
                p.Athlete.Firstname + " " + p.Athlete.Lastname,
                p.Athlete.Slug,
                p.Total,
                p.Weight.Value,
                p.Meet.IsRaw,
                p.Athlete.Gender.Value,
                p.Meet.Slug))
            .ToListAsync(cancellationToken);

        Gender parsedGender = Gender.Parse(gender);

        return rows
            .Select(r => new
            {
                r,
                IpfPoints = IpfPoints.Create(r.IsRaw, parsedGender, MeetCategory.Powerlifting, r.BodyWeight, r.Total).Value,
            })
            .GroupBy(x => x.r.AthleteId)
            .Select(g => g.OrderByDescending(x => x.IpfPoints).First())
            .OrderByDescending(x => x.IpfPoints)
            .Take(3)
            .Select((x, i) => new RankingEntry(
                i + 1,
                x.r.AthleteName,
                x.r.AthleteSlug,
                x.r.BodyWeight,
                x.IpfPoints,
                x.r.MeetSlug))
            .ToList();
    }

    private async Task<List<DashboardRecordEntry>> GetLatestRecordsAsync(
        string gender, CancellationToken cancellationToken)
    {
        var rows = await dbContext.Set<Record>()
            .AsNoTracking()
            .Where(r => r.AttemptId != null)
            .Where(r => r.IsCurrent)
            .Where(r => r.RecordCategoryId != RecordCategory.TotalWilks
                     && r.RecordCategoryId != RecordCategory.TotalIpfPoints)
            .Where(r => r.Attempt!.Participation.Athlete.Gender == Gender.Parse(gender))
            .OrderByDescending(r => r.Date)
            .ThenBy(r => Guid.NewGuid())
            .Take(3)
            .Select(r => new
            {
                r.RecordCategoryId,
                AthleteSlug = r.Attempt!.Participation.Athlete.Slug,
                AthleteName = r.Attempt.Participation.Athlete.Firstname + " " + r.Attempt.Participation.Athlete.Lastname,
                WeightCategory = r.WeightCategory.Title,
                AgeCategorySlug = r.AgeCategory.Slug,
                AgeCategoryTitle = r.AgeCategory.Title,
                Gender = r.Attempt.Participation.Athlete.Gender,
                r.IsRaw,
                r.Weight,
                MeetSlug = r.Attempt.Participation.Meet.Slug,
                r.Date,
            })
            .ToListAsync(cancellationToken);

        return rows
            .Select(r =>
            {
                string ageCategory = DisplayNames.ResolveAgeCategoryLabel(r.AgeCategorySlug, r.AgeCategoryTitle, r.Gender);

                return new DashboardRecordEntry(
                    r.RecordCategoryId.ToDisplayName(),
                    r.AthleteSlug,
                    r.AthleteName,
                    r.WeightCategory,
                    ageCategory,
                    r.IsRaw,
                    r.Weight,
                    r.MeetSlug,
                    r.Date);
            })
            .ToList();
    }

    private async Task<(List<TeamCompetitionStanding> Men, List<TeamCompetitionStanding> Women)> GetTeamStandingsAsync(
        int year, CancellationToken cancellationToken)
    {
        int bestN = TeamStandingsBuilder.GetBestN(year);

        List<TeamStandingsBuilder.TeamPointRow> rows = await dbContext.Set<Participation>()
            .Where(p => !p.Disqualified)
            .Where(p => p.Meet.IsInTeamCompetition)
            .Where(p => p.Meet.StartDate.Year == year)
            .Where(p => p.ClubId != null)
            .Where(p => p.TeamPoints != null && p.TeamPoints > 0)
            .Select(p => new TeamStandingsBuilder.TeamPointRow(
                p.ClubId!.Value,
                p.Club!.Title,
                p.Club.TitleShort,
                p.Club.Slug,
                p.Club.LogoImageFilename,
                p.Athlete.Gender.Value,
                p.MeetId,
                p.TeamPoints!.Value))
            .ToListAsync(cancellationToken);

        List<TeamCompetitionStanding> men = TeamStandingsBuilder
            .BuildStandings(rows.Where(r => r.Gender == "m"), bestN)
            .Take(3)
            .ToList();

        List<TeamCompetitionStanding> women = TeamStandingsBuilder
            .BuildStandings(rows.Where(r => r.Gender == "f"), bestN)
            .Take(3)
            .ToList();

        return (men, women);
    }

    private sealed record RawRankingRow(
        int AthleteId,
        string AthleteName,
        string AthleteSlug,
        decimal Total,
        decimal BodyWeight,
        bool IsRaw,
        string Gender,
        string MeetSlug);
}
