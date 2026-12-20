using KRAFT.Results.Contracts.Meets;

namespace KRAFT.Results.Contracts.Dashboard;

public sealed record DashboardSpotlight(
    MeetSummary Meet,
    DashboardBestLifter? BestLifterMen,
    DashboardBestLifter? BestLifterWomen,
    int RecordHolderCount,
    IReadOnlyList<DashboardRecordHolder> RecordHolders);
