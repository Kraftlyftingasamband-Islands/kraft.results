namespace KRAFT.Results.WebApi.Features.Platforms;

// A session's start moved later than announced. It is an estimate while the session before has lifts left.
internal sealed record class MovedStart(DateTime Start, bool IsEstimate);
