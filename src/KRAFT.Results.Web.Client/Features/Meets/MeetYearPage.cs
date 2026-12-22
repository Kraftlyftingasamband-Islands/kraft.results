using KRAFT.Results.Contracts.Meets;

namespace KRAFT.Results.Web.Client.Features.Meets;

public sealed record class MeetYearPage(IReadOnlyList<MeetSummary> Meets, MeetYears Years);
