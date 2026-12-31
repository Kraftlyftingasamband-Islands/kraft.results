namespace KRAFT.Results.WebApi.Features.Platforms;

// When a session starts: as announced, typed or suggested, unless moved by the session before running late.
internal sealed record class SessionStart(DateTime Announced, MovedStart? Moved)
{
    internal DateTime At => Moved?.Start ?? Announced;
}
