using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.WebApi.Abstractions;

namespace KRAFT.Results.WebApi.Features.Platforms.Live;

internal sealed class GetPlatformStateHandler(LivePlatforms platforms, TimeProvider timeProvider)
{
    public async Task<Result<PlatformState>> Handle(string slug, int number, CancellationToken cancellationToken)
    {
        Result<LivePlatformKey> key = await platforms.FindAsync(slug, number, cancellationToken);

        if (key.IsFailure)
        {
            return key.Error;
        }

        LivePlatform live = await platforms.LoadAsync(key.FromResult(), track: false, cancellationToken);
        SessionStart? start = await platforms.AwaitedStartAsync(live, cancellationToken);
        return live.ToState(timeProvider.GetUtcNow().UtcDateTime, start);
    }
}
