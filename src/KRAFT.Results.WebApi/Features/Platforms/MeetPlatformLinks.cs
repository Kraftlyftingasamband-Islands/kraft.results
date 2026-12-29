using KRAFT.Results.WebApi.Features.Meets;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Platforms;

internal static class MeetPlatformLinks
{
    // The "Pallur" links of the meet bar and of "Mót í vinnslu": the platforms with a group, by number, and only
    // on the meet days, since outside them the platform pages refuse with Platforms.MeetNotOngoing.
    internal static async Task<IReadOnlyList<int>> PlatformLinksAsync(
        this DbContext dbContext,
        int meetId,
        MeetDays days,
        DateOnly today,
        CancellationToken cancellationToken) =>
        days.IsOngoingOn(today)
            ? await dbContext.PlatformsWithGroup(meetId).Select(p => p.Number).ToListAsync(cancellationToken)
            : [];
}
