using System.Globalization;
using System.Security.Cryptography;
using System.Text;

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

// Every caller also gets their unseen answers as an athlete (UnseenAnswers).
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

        User caller = callerResult.FromResult();
        DateTime now = timeProvider.GetUtcNow().UtcDateTime;
        IReadOnlyList<UnseenAnswer> answers = await UnseenAnswers.LoadAsync(dbContext, caller, now, cancellationToken);
        ClubAdmin? appointment = await dbContext.GetActiveClubAdminAsync(caller.UserId, cancellationToken);
        bool isGlobalAdmin = httpContextService.IsInRole("Admin");
        HashSet<string> answerable = [];
        WaitingRequestCount? club = null;
        WaitingRequestCount? kraft = null;

        if (appointment is null && !isGlobalAdmin)
        {
            return new WaitingRequestCounts(club, kraft, RevisionOf(answerable), answers);
        }

        DateOnly today = DateOnly.FromDateTime(now);
        IReadOnlyList<WaitingNominationRequestRow> requestRows = await WaitingNominationRequests.LoadAsync(dbContext, today, cancellationToken);

        if (appointment is not null)
        {
            club = await CountForClubAsync(appointment.ClubId, today, cancellationToken);
            answerable.UnionWith((await ClubClaimIdsAsync(appointment.ClubId, cancellationToken)).Select(ClaimToken));
            answerable.UnionWith(requestRows.Where(r => r.ClubId == appointment.ClubId && r.IsOpen).Select(r => RequestToken(r.Request.NominationId)));
        }

        if (isGlobalAdmin)
        {
            IReadOnlyList<WaitingAthleteClaim> claims = await GetWaitingAthleteClaimsHandler.LoadAsync(dbContext, dbContext.Set<AthleteClaim>(), cancellationToken);
            kraft = await CountForKraftAsync(claims, requestRows, cancellationToken);

            // KRAFT also sees, and can answer, what waits on clubs: "Bíða svars frá félagi" and each meet's registration page.
            answerable.UnionWith(claims.Select(c => ClaimToken(c.ClaimId)));
            answerable.UnionWith(requestRows.Select(r => RequestToken(r.Request.NominationId)));
        }

        return new WaitingRequestCounts(club, kraft, RevisionOf(answerable), answers);
    }

    private static string ClaimToken(int claimId) => $"claim:{claimId.ToString(CultureInfo.InvariantCulture)}";

    private static string RequestToken(int nominationId) => $"request:{nominationId.ToString(CultureInfo.InvariantCulture)}";

    // A short, stable fingerprint of the set: the same items always give the same revision, in any order.
    private static string RevisionOf(IEnumerable<string> tokens)
    {
        string joined = string.Join('\n', tokens.Order(StringComparer.Ordinal));
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(joined));
        return Convert.ToHexStringLower(hash.AsSpan(0, 8));
    }

    private Task<List<int>> ClubClaimIdsAsync(int clubId, CancellationToken cancellationToken) =>
        dbContext.Set<AthleteClaim>()
            .Where(c => c.Status == AthleteClaimStatus.Waiting && AthletesInClub(clubId).Contains(c.AthleteId))
            .Select(c => c.AthleteClaimId)
            .ToListAsync(cancellationToken);

    private IQueryable<int> AthletesInClub(int clubId) =>
        dbContext.Set<Athlete>()
            .WithCurrentClub(CurrentClub.Today())
            .Where(a => a.Club != null && a.Club.ClubId == clubId)
            .Select(a => a.Athlete.AthleteId);

    private async Task<WaitingRequestCount> CountForClubAsync(int clubId, DateOnly today, CancellationToken cancellationToken)
    {
        IQueryable<int> athletesInClub = AthletesInClub(clubId);

        int claims = await dbContext.Set<AthleteClaim>()
            .CountAsync(c => c.Status == AthleteClaimStatus.Waiting && athletesInClub.Contains(c.AthleteId), cancellationToken);

        IReadOnlyList<ClubUpcomingMeet> upcomingMeets = await ClubUpcomingMeets.LoadAsync(dbContext, clubId, today, cancellationToken);
        List<ClubUpcomingMeet> meetsWithRequests = [.. upcomingMeets.Where(m => m.WaitingRequestCount > 0)];

        return new WaitingRequestCount(
            claims + meetsWithRequests.Sum(m => m.WaitingRequestCount),
            meetsWithRequests.Count == 0 ? null : meetsWithRequests.Min(m => m.Deadlines.RegistrationCloses));
    }

    private async Task<WaitingRequestCount> CountForKraftAsync(
        IReadOnlyList<WaitingAthleteClaim> claims,
        IReadOnlyList<WaitingNominationRequestRow> requestRows,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<WaitingNominationRequest> requests = await waitingOnKraftHandler.WaitingOnKraftAsync(requestRows, cancellationToken);

        return new WaitingRequestCount(
            claims.Count(c => !c.WaitsOnClub) + requests.Count,
            requests.Count == 0 ? null : requests.Min(r => r.AnswerBy));
    }
}
