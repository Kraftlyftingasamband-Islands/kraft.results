using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.WebApi.Features.Clubs.ClubAdmins;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Nominations.GetWaitingRequests;

// The requests to be registered that wait on KRAFT, on "Beiðnir": the lifter's club on the meet date has no active
// admin (DOMAIN.md § Club admin).
internal sealed class GetWaitingNominationRequestsHandler(ResultsDbContext dbContext, TimeProvider timeProvider)
{
    public async Task<IReadOnlyList<WaitingNominationRequest>> Handle(CancellationToken cancellationToken)
    {
        DateOnly today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        IReadOnlyList<WaitingNominationRequestRow> requests = await WaitingNominationRequests.LoadAsync(dbContext, today, cancellationToken);
        return await WaitingOnKraftAsync(requests, cancellationToken);
    }

    internal async Task<IReadOnlyList<WaitingNominationRequest>> WaitingOnKraftAsync(IReadOnlyList<WaitingNominationRequestRow> requests, CancellationToken cancellationToken)
    {
        List<int> clubIds = [.. requests.Where(r => r.ClubId is not null).Select(r => r.ClubId!.Value).Distinct()];
        List<int> clubsWithAdmin = await dbContext.Set<ClubAdmin>()
            .Where(a => a.EndedOn == null && clubIds.Contains(a.ClubId))
            .Select(a => a.ClubId)
            .Distinct()
            .ToListAsync(cancellationToken);

        return requests
            .Where(r => r.ClubId is not int clubId || !clubsWithAdmin.Contains(clubId))
            .Select(r => r.Request)
            .ToList();
    }
}
