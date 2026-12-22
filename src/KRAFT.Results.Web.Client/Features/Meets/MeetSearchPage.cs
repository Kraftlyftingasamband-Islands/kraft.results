using KRAFT.Results.Contracts.Meets;

namespace KRAFT.Results.Web.Client.Features.Meets;

// A type of its own, so data kept from the overview or a year page never shows as search results.
public sealed record class MeetSearchPage(IReadOnlyList<MeetSummary> Meets, MeetYears Years);
