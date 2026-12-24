using KRAFT.Results.Contracts.Claims;
using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.Contracts.Users;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Athletes;
using KRAFT.Results.WebApi.Features.Athletes.Claims;
using KRAFT.Results.WebApi.Features.Athletes.Claims.GetWaiting;
using KRAFT.Results.WebApi.Features.Athletes.ClubHistory;
using KRAFT.Results.WebApi.Features.Clubs.ClubAdmins;
using KRAFT.Results.WebApi.Features.Nominations;
using KRAFT.Results.WebApi.Features.Nominations.GetWaitingRequests;
using KRAFT.Results.WebApi.Services;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Users.GetMyWaitingRequests;

// Each number counts exactly what the page it leads to lists: "Mitt félag" for the club, and the section
// "Bíða svars frá KRAFT" on "Beiðnir" for KRAFT. Club admin rights come from the database, never the token
// (docs/adr/0007-club-admin-rights-from-database.md).
internal sealed class GetMyWaitingRequestsHandler(
    ResultsDbContext dbContext,
    IHttpContextService httpContextService,
    TimeProvider timeProvider,
    GetWaitingNominationRequestsHandler waitingOnKraftHandler)
{
    public async Task<Result<WaitingRequestCounts>> Handle(CancellationToken cancellationToken)
    {
        Result<User> callerResult = await dbContext.GetUserAsync(httpContextService, cancellationToken);

        if (callerResult.IsFailure)
        {
            return callerResult.Error;
        }

        ClubAdmin? appointment = await dbContext.GetActiveClubAdminAsync(callerResult.FromResult().UserId, cancellationToken);

        WaitingRequestCount? club = appointment is null ? null : await CountForClubAsync(appointment.ClubId, cancellationToken);
        WaitingRequestCount? kraft = httpContextService.IsInRole("Admin") ? await CountForKraftAsync(cancellationToken) : null;

        return new WaitingRequestCounts(club, kraft);
    }

    private async Task<WaitingRequestCount> CountForClubAsync(int clubId, CancellationToken cancellationToken)
    {
        IQueryable<int> athletesInClub = dbContext.Set<Athlete>()
            .WithCurrentClub(CurrentClub.Today())
            .Where(a => a.Club != null && a.Club.ClubId == clubId)
            .Select(a => a.Athlete.AthleteId);

        int claims = await dbContext.Set<AthleteClaim>()
            .CountAsync(c => c.Status == AthleteClaimStatus.Waiting && athletesInClub.Contains(c.AthleteId), cancellationToken);

        DateOnly today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        IReadOnlyList<ClubUpcomingMeet> upcomingMeets = await ClubUpcomingMeets.LoadAsync(dbContext, clubId, today, cancellationToken);
        List<ClubUpcomingMeet> meetsWithRequests = [.. upcomingMeets.Where(m => m.WaitingRequestCount > 0)];

        return new WaitingRequestCount(
            claims + meetsWithRequests.Sum(m => m.WaitingRequestCount),
            meetsWithRequests.Count == 0 ? null : meetsWithRequests.Min(m => m.Deadlines.RegistrationCloses));
    }

    private async Task<WaitingRequestCount> CountForKraftAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<WaitingAthleteClaim> claims = await GetWaitingAthleteClaimsHandler.LoadAsync(dbContext, dbContext.Set<AthleteClaim>(), cancellationToken);
        IReadOnlyList<WaitingNominationRequest> requests = await waitingOnKraftHandler.Handle(cancellationToken);

        return new WaitingRequestCount(
            claims.Count(c => !c.WaitsOnClub) + requests.Count,
            requests.Count == 0 ? null : requests.Min(r => r.AnswerBy));
    }
}
