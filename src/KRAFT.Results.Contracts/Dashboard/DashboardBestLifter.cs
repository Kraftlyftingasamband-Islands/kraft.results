namespace KRAFT.Results.Contracts.Dashboard;

public sealed record DashboardBestLifter(
    string AthleteName,
    string AthleteSlug,
    string WeightCategory,
    string AgeCategory,
    decimal IpfPoints);
