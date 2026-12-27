namespace KRAFT.Results.WebApi.Features.Platforms.Live;

// An IPF rule a weight breaks, with the sentence the operator screen shows (DOMAIN.md § Rule warnings).
internal sealed record class BrokenRule(string Code, string Message);
