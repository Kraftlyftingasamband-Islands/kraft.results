using KRAFT.Results.WebApi.Features.Nominations;
using KRAFT.Results.WebApi.Features.Participations;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Platforms;

internal static class LotDraw
{
    // Drawing again would change numbers lifters already weighed in with or lifted by (DOMAIN.md § Lot number).
    internal static async Task<bool> IsLockedAsync(ResultsDbContext dbContext, int meetId, CancellationToken cancellationToken) =>
        await dbContext.ActiveNominations().AnyAsync(n => n.MeetId == meetId && n.ParticipationId != null, cancellationToken)
        || await dbContext.Set<Participation>().AnyAsync(p => p.MeetId == meetId && p.Attempts.Count > 0, cancellationToken);
}
