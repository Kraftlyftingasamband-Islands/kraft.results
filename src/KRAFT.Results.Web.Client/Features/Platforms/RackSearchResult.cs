namespace KRAFT.Results.Web.Client.Features.Platforms;

// A lifter the search box on "Statíf" lists. GroupId is null for a lifter without a group.
internal sealed record class RackSearchResult(string AthleteSlug, string Name, int? LotNo, int? GroupId, string Group);
