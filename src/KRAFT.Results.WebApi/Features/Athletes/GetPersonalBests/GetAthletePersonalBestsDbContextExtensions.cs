using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.WebApi.Enums;
using KRAFT.Results.WebApi.Features.Attempts;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.Features.Participations;
using KRAFT.Results.WebApi.Features.Records;
using KRAFT.Results.WebApi.ValueObjects;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Athletes.GetPersonalBests;

internal static class GetAthletePersonalBestsDbContextExtensions
{
    internal static async Task<ILookup<int, AthleteRecordMatch>> LoadLiftMatchesByAttemptIdAsync(
        this ResultsDbContext dbContext,
        IReadOnlyList<int> attemptIds,
        int? currentEraId,
        CancellationToken cancellationToken)
    {
        if (attemptIds.Count == 0)
        {
            return Enumerable
                .Empty<LiftMatchRow>()
                .ToLookup(x => x.AttemptId, x => x.ToMatch());
        }

        List<LiftMatchRow> rows = await dbContext.Set<Record>()
            .AsNoTracking()
            .Where(r => r.AttemptId != null)
            .Where(r => attemptIds.Contains(r.AttemptId!.Value))
            .Where(r => r.IsCurrent)
            .Where(r => r.EraId == currentEraId)
            .Select(r => new LiftMatchRow(
                r.AttemptId!.Value,
                r.AgeCategory.Slug,
                r.AgeCategory.Title,
                r.WeightCategory.Title,
                r.RecordCategoryId,
                r.Attempt!.Participation.Meet.Category != MeetCategory.Powerlifting,
                r.Attempt.Participation.Athlete.Gender))
            .ToListAsync(cancellationToken);

        return rows.ToLookup(r => r.AttemptId, r => r.ToMatch());
    }

    internal static async Task<ILookup<int, AthleteRecordMatch>> LoadTotalMatchesByParticipationIdAsync(
        this ResultsDbContext dbContext,
        IReadOnlyList<int> participationIds,
        int? currentEraId,
        CancellationToken cancellationToken)
    {
        if (participationIds.Count == 0)
        {
            return Enumerable
                .Empty<TotalMatchRow>()
                .ToLookup(x => x.ParticipationId, x => x.ToMatch());
        }

        List<TotalMatchRow> rows = await dbContext.Set<Record>()
            .AsNoTracking()
            .Where(r => r.AttemptId != null)
            .Where(r => participationIds.Contains(r.Attempt!.ParticipationId))
            .Where(r => r.RecordCategoryId == RecordCategory.Total)
            .Where(r => r.IsCurrent)
            .Where(r => r.EraId == currentEraId)
            .Select(r => new TotalMatchRow(
                r.Attempt!.ParticipationId,
                r.AgeCategory.Slug,
                r.AgeCategory.Title,
                r.WeightCategory.Title,
                r.Attempt.Participation.Athlete.Gender))
            .ToListAsync(cancellationToken);

        return rows.ToLookup(r => r.ParticipationId, r => r.ToMatch());
    }

    internal static async Task<ILookup<ResultGroup, ResultOnMeetDate>> LoadResultHistoryAsync(
        this ResultsDbContext dbContext,
        string slug,
        CancellationToken cancellationToken)
    {
        List<HistoryRow> lifts = await dbContext.Set<Attempt>()
            .AsNoTracking()
            .Where(x => x.Participation.Athlete.Slug == slug)
            .Where(x => !x.Participation.Disqualified)
            .Where(x => x.Participation.Meet.PublishedResults)
            .Where(x => x.Good)
            .Where(x => x.Weight > 0)
            .GroupBy(x => new
            {
                x.Discipline,
                x.Participation.Meet.IsRaw,
                x.Participation.Meet.Category,
                x.Participation.Meet.StartDate,
            })
            .Select(g => new HistoryRow(
                g.Key.Discipline,
                g.Key.IsRaw,
                g.Key.Category,
                g.Key.StartDate,
                g.Max(a => a.Weight)))
            .ToListAsync(cancellationToken);

        List<HistoryRow> totals = await dbContext.Set<Participation>()
            .AsNoTracking()
            .Where(p => p.Athlete.Slug == slug)
            .Where(p => !p.Disqualified)
            .Where(p => p.Meet.PublishedResults)
            .Where(p => p.Meet.Category == MeetCategory.Powerlifting)
            .Where(p => p.Total > 0)
            .GroupBy(p => new
            {
                p.Meet.IsRaw,
                p.Meet.StartDate,
            })
            .Select(g => new HistoryRow(
                Discipline.None,
                g.Key.IsRaw,
                MeetCategory.Powerlifting,
                g.Key.StartDate,
                g.Max(p => p.Total)))
            .ToListAsync(cancellationToken);

        return lifts
            .Concat(totals)
            .ToLookup(
                r => new ResultGroup(r.Discipline, r.IsRaw, r.Category),
                r => new ResultOnMeetDate(r.MeetDate, r.Weight));
    }

    internal static async Task<Dictionary<int, TotalBreakdown>> LoadTotalBreakdownsByParticipationIdAsync(
        this ResultsDbContext dbContext,
        IReadOnlyList<int> participationIds,
        CancellationToken cancellationToken)
    {
        if (participationIds.Count == 0)
        {
            return [];
        }

        return await dbContext.Set<Participation>()
            .AsNoTracking()
            .Where(p => participationIds.Contains(p.ParticipationId))
            .Select(p => new
            {
                p.ParticipationId,
                Breakdown = new TotalBreakdown(
                    p.Squat,
                    p.Benchpress,
                    p.Deadlift,
                    IpfPoints.Create(p.Meet.IsRaw, p.Athlete.Gender, p.Meet.Category, p.Weight.Value, p.Total)),
            })
            .ToDictionaryAsync(x => x.ParticipationId, x => x.Breakdown, cancellationToken);
    }

    private sealed record HistoryRow(
        Discipline Discipline,
        bool IsRaw,
        MeetCategory Category,
        DateTime MeetDate,
        decimal Weight);

    private sealed record LiftMatchRow(
        int AttemptId,
        string? AgeCategorySlug,
        string AgeCategoryTitle,
        string WeightCategory,
        RecordCategory RecordCategoryId,
        bool IsSingleLift,
        string Gender)
    {
        internal AthleteRecordMatch ToMatch() => new(
            DisplayNames.ResolveAgeCategoryLabel(AgeCategorySlug, AgeCategoryTitle, Gender),
            WeightCategory,
            IsWithinPowerlifting: (RecordCategoryId == RecordCategory.BenchSingle || RecordCategoryId == RecordCategory.DeadliftSingle) && !IsSingleLift,
            IsSingleLift,
            IsStandaloneDiscipline: RecordCategoryId == RecordCategory.Bench || RecordCategoryId == RecordCategory.Deadlift);
    }

    private sealed record TotalMatchRow(
        int ParticipationId,
        string? AgeCategorySlug,
        string AgeCategoryTitle,
        string WeightCategory,
        string Gender)
    {
        internal AthleteRecordMatch ToMatch() => new(
            DisplayNames.ResolveAgeCategoryLabel(AgeCategorySlug, AgeCategoryTitle, Gender),
            WeightCategory,
            IsWithinPowerlifting: false,
            IsSingleLift: false,
            IsStandaloneDiscipline: false);
    }
}
