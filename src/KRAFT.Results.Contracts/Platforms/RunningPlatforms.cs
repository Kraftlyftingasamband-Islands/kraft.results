namespace KRAFT.Results.Contracts.Platforms;

// Whether any platform is being run right now, for GET /platforms/running (DOMAIN.md § Running a platform). It names
// no meet, as anyone may ask.
public sealed record class RunningPlatforms(bool Running);
