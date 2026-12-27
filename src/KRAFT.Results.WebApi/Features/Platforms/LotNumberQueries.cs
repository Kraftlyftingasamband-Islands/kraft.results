using KRAFT.Results.WebApi.Features.Nominations;
using KRAFT.Results.WebApi.Features.Participations;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Platforms;

internal static class LotNumberQueries
{
    // The number a lifter registered or added after the draw gets; none before it (DOMAIN.md § Lot number).
    internal static async Task<LotNumber?> NextLotAsync(this DbContext dbContext, int meetId, CancellationToken cancellationToken)
    {
        int highestRegistration = await dbContext.ActiveNominations()
            .Where(n => n.MeetId == meetId)
            .MaxAsync(n => n.LotNo, cancellationToken) ?? 0;

        int highestParticipation = await dbContext.Set<Participation>()
            .Where(p => p.MeetId == meetId)
            .MaxAsync(p => (int?)p.LotNo, cancellationToken) ?? 0;

        return LotNumber.After(Math.Max(highestRegistration, highestParticipation));
    }
}
