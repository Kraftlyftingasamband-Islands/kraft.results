using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Clubs;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.WebApi.Enums;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.Features.Participations;
using KRAFT.Results.WebApi.Features.TeamCompetition;
using KRAFT.Results.WebApi.ValueObjects;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Clubs.GetSeason;

internal sealed class GetClubSeasonHandler(ResultsDbContext dbContext)
{
    private const int TopLifterCount = 5;

    public async Task<ClubSeason?> Handle(string slug, int year, CancellationToken cancellationToken)
    {
        bool clubExists = await dbContext.Set<Club>().AnyAsync(c => c.Slug == slug, cancellationToken);

        if (!clubExists)
        {
            return null;
        }

        DateTime today = DateTime.UtcNow.Date;

        var rows = await dbContext.Set<Participation>()
            .Where(ClubResults.Of(slug, today))
            .Where(p => p.Meet.StartDate.Year == year)
            .Select(p => new
            {
                p.ParticipationId,
                p.MeetId,
                MeetSlug = p.Meet.Slug,
                MeetTitle = p.Meet.Title,
                p.Meet.StartDate,
                p.Meet.Category,
                p.Meet.IsRaw,
                p.Place,
                p.Disqualified,
                Athlete = p.Athlete.Firstname + " " + p.Athlete.Lastname,
                AthleteSlug = p.Athlete.Slug,
                p.AthleteId,
                p.Athlete.ProfileImageFilename,
                p.Athlete.Gender,
                AgeCategorySlug = p.AgeCategory != null && p.AgeCategory.TitleShort != null ? p.AgeCategory.Slug : null,
                WeightCategory = p.WeightCategory != null ? p.WeightCategory.Title : string.Empty,
                BodyWeight = p.Weight.Value,
                p.Total,
                p.Benchpress,
                Attempts = p.Attempts
                    .Where(a => a.Round < 4)
                    .Select(a => new { a.Discipline, a.Round, a.Weight, a.Good })
                    .ToList(),
            })
            .ToListAsync(cancellationToken);

        List<SeasonEntry> entries = rows
            .Select(r => new SeasonEntry(
                r.ParticipationId,
                r.MeetId,
                r.MeetSlug,
                r.MeetTitle,
                DateOnly.FromDateTime(r.StartDate),
                r.Category,
                r.IsRaw,
                r.AthleteId,
                r.Gender,
                r.ProfileImageFilename,
                r.BodyWeight,
                r.Total,
                new ClubSeasonResult(
                    r.ParticipationId,
                    r.Place,
                    r.Athlete,
                    r.AthleteSlug,
                    r.WeightCategory,
                    r.AgeCategorySlug?.ToAgeCategoryLabel(r.Gender) ?? string.Empty,
                    ParticipationDisplayTotal.Compute(
                        r.Category,
                        r.Total,
                        r.Attempts.Select(a => new MeetAttempt(a.Discipline, a.Round, a.Weight, a.Good))),
                    IpfPoints.ForParticipation(r.Disqualified, r.Category, r.IsRaw, r.Gender, r.BodyWeight, r.Total, r.Benchpress).Value,
                    r.Disqualified)))
            .ToList();

        List<ClubSeasonMeet> meets = Meets(entries);
        List<ClubSeasonStanding> standings = entries.Count == 0
            ? []
            : ClubTeamStandings.For(slug, year, await TeamPointRows.ForYearsAsync(dbContext, [year], cancellationToken));

        return new ClubSeason(
            year,
            entries.Select(e => e.AthleteId).Distinct().Count(),
            meets.Count,
            meets.Sum(m => m.GoldCount),
            meets.Sum(m => m.SilverCount),
            meets.Sum(m => m.BronzeCount),
            standings,
            TopLifters(entries, Gender.Female),
            TopLifters(entries, Gender.Male),
            meets);
    }

    // Best IPF GL points from classic powerlifting totals, one row per athlete.
    private static List<ClubSeasonTopLifter> TopLifters(IEnumerable<SeasonEntry> entries, Gender gender) =>
        entries
            .Where(e => e.Gender == gender
                && e.IsRaw
                && e.Category == MeetCategory.Powerlifting
                && !e.Result.Disqualified
                && e.StoredTotal > 0)
            .OrderByDescending(e => e.Result.IpfPoints)
            .ThenBy(e => e.BodyWeight)
            .ThenBy(e => e.StartDate)
            .ThenBy(e => e.ParticipationId)
            .DistinctBy(e => e.AthleteId)
            .Take(TopLifterCount)
            .Select(e => new ClubSeasonTopLifter(
                e.Result.AthleteSlug,
                e.Result.Athlete,
                e.ProfileImageFilename,
                e.Result.WeightCategory,
                e.Result.Total,
                e.Result.IpfPoints))
            .ToList();

    private static List<ClubSeasonMeet> Meets(IEnumerable<SeasonEntry> entries) =>
        entries
            .GroupBy(e => e.MeetId)
            .Select(g =>
            {
                SeasonEntry first = g.First();
                List<ClubSeasonResult> placed = g.Select(e => e.Result).Where(r => !r.Disqualified).ToList();

                return new ClubSeasonMeet(
                    first.MeetId,
                    first.MeetSlug,
                    first.MeetTitle,
                    first.StartDate,
                    first.Category == MeetCategory.Powerlifting,
                    placed.Count(r => r.Rank == 1),
                    placed.Count(r => r.Rank == 2),
                    placed.Count(r => r.Rank == 3),
                    g.Select(e => e.Result)
                        .OrderBy(r => r.Disqualified)
                        .ThenBy(r => r.Rank <= 0)
                        .ThenBy(r => r.Rank)
                        .ThenBy(r => r.Athlete, StringComparer.Ordinal)
                        .ToList());
            })
            .OrderByDescending(m => m.StartDate)
            .ThenByDescending(m => m.MeetId)
            .ToList();

    private sealed record class SeasonEntry(
        int ParticipationId,
        int MeetId,
        string MeetSlug,
        string MeetTitle,
        DateOnly StartDate,
        MeetCategory Category,
        bool IsRaw,
        int AthleteId,
        Gender Gender,
        string? ProfileImageFilename,
        decimal BodyWeight,
        decimal StoredTotal,
        ClubSeasonResult Result);
}
