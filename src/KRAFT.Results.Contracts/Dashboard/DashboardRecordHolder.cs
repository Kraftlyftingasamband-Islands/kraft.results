namespace KRAFT.Results.Contracts.Dashboard;

public sealed record DashboardRecordHolder(
    string AthleteName,
    string AthleteSlug,
    IReadOnlyList<string> Lifts);
