using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.WebApi.Features.Attempts;
using KRAFT.Results.WebApi.Features.Eras;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.Features.Participations;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Athletes.GetPersonalBests;

internal sealed class GetAthletePersonalBestsHandler(ResultsDbContext dbContext, TimeProvider timeProvider)
{
    public async Task<List<AthletePersonalBest>> Handle(string slug, CancellationToken cancellationToken)
    {
        List<PersonalBest> bestLifts = await dbContext.Set<Attempt>()
            .Where(x => x.Participation.Athlete.Slug == slug)
            .Where(x => !x.Participation.Disqualified)
            .Where(x => x.Participation.Meet.PublishedResults)
            .Where(x => x.Good)
            .Where(x => x.Weight > 0)
            .GroupBy(x => new
            {
                x.Discipline,
                x.Participation.Meet.IsRaw,
                Category = (int)x.Participation.Meet.Category,
            })
            .OrderBy(x => x.Key.Category)
            .Select(x => x
                .OrderByDescending(a => a.Weight)
                .ThenBy(a => a.Participation.Meet.StartDate)
                .ThenBy(a => a.AttemptId)
                .Select(a => new PersonalBest(
                    a.Participation.Meet.IsRaw,
                    a.Participation.Meet.Category != MeetCategory.Powerlifting,
                    a.Discipline,
                    a.Weight,
                    a.Participation.WeightCategory.Title,
                    a.Participation.Weight.Value,
                    a.Participation.Meet.Slug,
                    a.Participation.Meet.Category,
                    a.Participation.Meet.StartDate,
                    SourceAttemptId: a.AttemptId,
                    SourceParticipationId: null))
                .First())
            .ToListAsync(cancellationToken);

        List<PersonalBest> bestTotals = await dbContext.Set<Participation>()
            .Where(p => p.Athlete.Slug == slug)
            .Where(p => !p.Disqualified)
            .Where(p => p.Meet.PublishedResults)
            .Where(p => p.Meet.Category == MeetCategory.Powerlifting)
            .Where(p => p.Total > 0)
            .GroupBy(p => new
            {
                Category = (int)p.Meet.Category,
                p.Meet.IsRaw,
            })
            .Select(g => g
                .OrderByDescending(p => p.Total)
                .ThenBy(p => p.Meet.StartDate)
                .ThenBy(p => p.ParticipationId)
                .Select(p => new PersonalBest(
                    p.Meet.IsRaw,
                    false,
                    Discipline.None,
                    p.Total,
                    p.WeightCategory.Title,
                    p.Weight.Value,
                    p.Meet.Slug,
                    p.Meet.Category,
                    p.Meet.StartDate,
                    SourceAttemptId: null,
                    SourceParticipationId: p.ParticipationId))
                .First())
            .ToListAsync(cancellationToken);

        List<PersonalBest> combined = [.. bestLifts, .. bestTotals];

        List<int> liftAttemptIds = combined
            .Where(x => x.SourceAttemptId.HasValue)
            .Select(x => x.SourceAttemptId!.Value)
            .ToList();

        List<int> totalParticipationIds = combined
            .Where(x => x.SourceParticipationId.HasValue)
            .Select(x => x.SourceParticipationId!.Value)
            .ToList();

        DateOnly today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        int? currentEraId = (await dbContext.FindCurrentEraAsync(today, cancellationToken))?.EraId;

        ILookup<int, AthleteRecordMatch> liftMatchesByAttemptId =
            await dbContext.LoadLiftMatchesByAttemptIdAsync(liftAttemptIds, currentEraId, cancellationToken);

        ILookup<int, AthleteRecordMatch> totalMatchesByParticipationId =
            await dbContext.LoadTotalMatchesByParticipationIdAsync(totalParticipationIds, currentEraId, cancellationToken);

        ILookup<ResultGroup, ResultOnMeetDate> resultHistory =
            await dbContext.LoadResultHistoryAsync(slug, cancellationToken);

        Dictionary<int, TotalBreakdown> totalBreakdownsByParticipationId =
            await dbContext.LoadTotalBreakdownsByParticipationIdAsync(totalParticipationIds, cancellationToken);

        List<AthletePersonalBest> personalBests = combined
            .OrderBy(x => (int)x.Category)
            .Select(x => new AthletePersonalBest(
                x.IsRaw,
                x.IsSingleLiftRecord,
                x.Discipline,
                x.Weight,
                x.WeightCategoryTitle,
                x.BodyWeight,
                x.MeetSlug,
                x.Category.ToDisplayName(),
                DateOnly.FromDateTime(x.MeetDate),
                Matches: ResolveMatches(x, liftMatchesByAttemptId, totalMatchesByParticipationId),
                PreviousBest: FindPreviousBest(x, resultHistory),
                TotalBreakdown: ResolveTotalBreakdown(x, totalBreakdownsByParticipationId)))
            .ToList();

        return personalBests;
    }

    private static IReadOnlyList<AthleteRecordMatch> ResolveMatches(
        PersonalBest pb,
        ILookup<int, AthleteRecordMatch> liftMatchesByAttemptId,
        ILookup<int, AthleteRecordMatch> totalMatchesByParticipationId)
    {
        if (pb.SourceAttemptId.HasValue)
        {
            return [.. liftMatchesByAttemptId[pb.SourceAttemptId.Value]];
        }

        if (pb.SourceParticipationId.HasValue)
        {
            return [.. totalMatchesByParticipationId[pb.SourceParticipationId.Value]];
        }

        return [];
    }

    private static TotalBreakdown? ResolveTotalBreakdown(
        PersonalBest pb,
        Dictionary<int, TotalBreakdown> totalBreakdownsByParticipationId) =>
        pb.SourceParticipationId is int participationId
            ? totalBreakdownsByParticipationId.GetValueOrDefault(participationId)
            : null;

    private static PreviousBest? FindPreviousBest(
        PersonalBest pb,
        ILookup<ResultGroup, ResultOnMeetDate> resultHistory) =>
        resultHistory[new ResultGroup(pb.Discipline, pb.IsRaw, pb.Category)]
            .Where(r => r.MeetDate < pb.MeetDate)
            .OrderByDescending(r => r.Weight)
            .ThenBy(r => r.MeetDate)
            .Select(r => new PreviousBest(r.Weight, DateOnly.FromDateTime(r.MeetDate)))
            .FirstOrDefault();

    private sealed record class PersonalBest(
        bool IsRaw,
        bool IsSingleLiftRecord,
        Discipline Discipline,
        decimal Weight,
        string WeightCategoryTitle,
        decimal BodyWeight,
        string MeetSlug,
        MeetCategory Category,
        DateTime MeetDate,
        int? SourceAttemptId,
        int? SourceParticipationId);
}
