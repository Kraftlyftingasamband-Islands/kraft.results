using KRAFT.Results.Contracts.Athletes;

namespace KRAFT.Results.Web.Client.Features.Athletes;

public sealed record class AthleteLetterData(AthletesOverview Overview, IReadOnlyList<AthleteSummary> Athletes);
