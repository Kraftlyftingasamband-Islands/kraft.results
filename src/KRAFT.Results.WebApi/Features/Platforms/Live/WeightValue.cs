namespace KRAFT.Results.WebApi.Features.Platforms.Live;

// A round's requested weight; null when none was handed in.
internal sealed record class WeightValue(decimal? Weight);
