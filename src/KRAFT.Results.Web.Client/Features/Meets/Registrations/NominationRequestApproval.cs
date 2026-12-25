namespace KRAFT.Results.Web.Client.Features.Meets.Registrations;

// The classes the club or KRAFT chose for a request it approves.
public sealed record class NominationRequestApproval(NominationRequestItem Request, string AgeCategorySlug, int WeightCategoryId);
