namespace KRAFT.Results.WebApi.Features.Platforms.Live;

internal sealed record class AttemptValue(decimal Weight, bool Good, DateTime? JudgedAt);
