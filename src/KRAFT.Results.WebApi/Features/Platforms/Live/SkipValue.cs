namespace KRAFT.Results.WebApi.Features.Platforms.Live;

// A skipped round's weight: the next round's given weight is as after a failed lift at it.
internal sealed record class SkipValue(decimal? Weight);
