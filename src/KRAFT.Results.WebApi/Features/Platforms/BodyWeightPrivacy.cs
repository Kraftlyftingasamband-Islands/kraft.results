using KRAFT.Results.WebApi.Features.Meets;

namespace KRAFT.Results.WebApi.Features.Platforms;

// When a lifter's body weight at a meet is public (DOMAIN.md § Weigh-in).
internal sealed class BodyWeightPrivacy
{
    // Null once the meet's last day has passed, when every body weight is public.
    private readonly PlatformStart? _start;

    private BodyWeightPrivacy(PlatformStart? start)
    {
        _start = start;
    }

    internal static async Task<BodyWeightPrivacy> LoadAsync(ResultsDbContext dbContext, Meet meet, TimeProvider timeProvider, CancellationToken cancellationToken)
    {
        DateOnly today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);

        return today > meet.Days.LastDay
            ? new BodyWeightPrivacy(null)
            : new BodyWeightPrivacy(await PlatformStart.LoadAsync(dbContext, new PreparationMeet(meet), cancellationToken));
    }

    // hasAttempt counts every stored attempt, 4th attempts and failed ones included.
    internal bool IsPublic(int? groupId, bool hasAttempt) =>
        _start is null || hasAttempt || _start.StartedPlatform(groupId) is not null;
}
