using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Dashboard;
using KRAFT.Results.WebApi.Enums;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.ValueObjects;

namespace KRAFT.Results.WebApi.Features.Dashboard.GetDashboard;

internal static class DashboardSpotlightSelection
{
    private const int RecordHolderLimit = 3;

    internal static DashboardBestLifter? PickBestLifter(IEnumerable<BestLifterCandidate> candidates, Gender gender) =>
        candidates
            .Where(c => c.Gender == gender)
            .Select(c => (Candidate: c, Points: c.IpfPoints()))
            .OrderByDescending(x => x.Points)
            .ThenBy(x => x.Candidate.BodyWeight)
            .ThenBy(x => x.Candidate.ParticipationId)
            .Select(x => new DashboardBestLifter(
                x.Candidate.AthleteName,
                x.Candidate.AthleteSlug,
                x.Candidate.WeightCategory,
                DisplayNames.ResolveAgeCategoryLabel(x.Candidate.AgeCategorySlug, x.Candidate.AgeCategoryTitle, x.Candidate.Gender),
                x.Points))
            .FirstOrDefault();

    internal static (int Count, List<DashboardRecordHolder> Top) BuildRecordHolders(IEnumerable<MeetRecordRow> records)
    {
        List<DashboardRecordHolder> holders = records
            .GroupBy(r => r.AthleteSlug)
            .Select(g => new DashboardRecordHolder(
                g.First().AthleteName,
                g.Key,
                g.Select(r => r.Category.ToBaseLift())
                    .Distinct()
                    .Order()
                    .Select(c => c.ToDisplayName())
                    .ToList()))
            .ToList();

        List<DashboardRecordHolder> top = holders
            .OrderByDescending(h => h.Lifts.Count)
            .ThenBy(h => h.AthleteName, StringComparer.Ordinal)
            .Take(RecordHolderLimit)
            .ToList();

        return (holders.Count, top);
    }

    internal sealed record BestLifterCandidate(
        int ParticipationId,
        string AthleteName,
        string AthleteSlug,
        Gender Gender,
        string WeightCategory,
        string? AgeCategorySlug,
        string AgeCategoryTitle,
        decimal BodyWeight,
        decimal Total,
        decimal Benchpress,
        MeetCategory Category,
        bool IsRaw,
        bool Disqualified)
    {
        internal decimal IpfPoints() =>
            ValueObjects.IpfPoints.ForParticipation(Disqualified, Category, IsRaw, Gender, BodyWeight, Total, Benchpress).Value;
    }

    internal sealed record MeetRecordRow(string AthleteName, string AthleteSlug, RecordCategory Category);
}
