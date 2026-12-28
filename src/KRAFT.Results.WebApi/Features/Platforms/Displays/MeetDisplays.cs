using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Platforms.Live;
using KRAFT.Results.WebApi.Services;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Platforms.Displays;

// The "Skjáir" card's links, for those MeetOperatorAccess admits on a domestic meet (DOMAIN.md § Displays).
internal sealed class MeetDisplays(ResultsDbContext dbContext, IHttpContextService httpContextService, TimeProvider timeProvider)
{
    // Platforms with a group, until the meet's last day has passed; none otherwise, so the card is hidden.
    internal async Task<Result<IReadOnlyList<MeetDisplayLink>>> GetAsync(string slug, CancellationToken cancellationToken)
    {
        Result<PreparationMeet> meet = await PreparationMeet.FindAsync(dbContext, httpContextService, timeProvider, slug, cancellationToken);

        if (meet.IsFailure)
        {
            return meet.Error;
        }

        int meetId = meet.FromResult().MeetId;

        if (DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime) > meet.FromResult().Meet.Days.LastDay)
        {
            return new Result<IReadOnlyList<MeetDisplayLink>>([]);
        }

        List<Platform> platforms = await dbContext.Set<Platform>()
            .AsNoTracking()
            .Where(p => p.MeetId == meetId && dbContext.Set<LiftingGroup>().Any(g => g.PlatformId == p.PlatformId))
            .OrderBy(p => p.Number)
            .ToListAsync(cancellationToken);

        return new Result<IReadOnlyList<MeetDisplayLink>>([.. platforms.Select(p => new MeetDisplayLink(p.Number, p.DisplayKey.Value))]);
    }

    internal async Task<Result<MeetDisplayLink>> RenewAsync(string slug, int number, CancellationToken cancellationToken)
    {
        Result<PreparationMeet> meet = await PreparationMeet.FindAsync(dbContext, httpContextService, timeProvider, slug, cancellationToken);

        if (meet.IsFailure)
        {
            return meet.Error;
        }

        int meetId = meet.FromResult().MeetId;
        Platform? platform = await dbContext.Set<Platform>().FirstOrDefaultAsync(p => p.MeetId == meetId && p.Number == number, cancellationToken);

        if (platform is null)
        {
            return PreparationErrors.PlatformNotFound;
        }

        platform.RenewDisplayKey();

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return LivePlatformErrors.Changed;
        }

        return new MeetDisplayLink(platform.Number, platform.DisplayKey.Value);
    }
}
