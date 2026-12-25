using KRAFT.Results.Contracts.Claims;
using KRAFT.Results.Contracts.Clubs;
using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Athletes;
using KRAFT.Results.WebApi.Features.Athletes.Claims;
using KRAFT.Results.WebApi.Features.Athletes.Claims.GetWaiting;
using KRAFT.Results.WebApi.Features.Athletes.ClubHistory;
using KRAFT.Results.WebApi.Features.Nominations;
using KRAFT.Results.WebApi.Features.Nominations.GetWaitingRequests;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.Services;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Clubs.ClubAdmins.GetPanel;

// "Mitt félag": what waits on the club and who can act for it (DOMAIN.md § Club admin, § Registration).
internal sealed class GetClubAdminPanelHandler(
    ResultsDbContext dbContext,
    IHttpContextService httpContextService,
    TimeProvider timeProvider)
{
    public async Task<Result<ClubAdminPanel>> Handle(string slug, CancellationToken cancellationToken)
    {
        Result<ClubAdminAccess> accessResult = await ClubAdminAccess.ForCallerAsync(dbContext, httpContextService, cancellationToken);

        if (accessResult.IsFailure)
        {
            return accessResult.Error;
        }

        ClubAdminAccess access = accessResult.FromResult();

        Club? club = await dbContext.Set<Club>()
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Slug == slug, cancellationToken);

        if (club is null)
        {
            return ClubErrors.ClubNotFound;
        }

        if (!access.Covers(club.ClubId))
        {
            return ClubAdminErrors.Forbidden;
        }

        int clubId = club.ClubId;

        IQueryable<int> athletesInClub = dbContext.Set<Athlete>()
            .WithCurrentClub(CurrentClub.Today())
            .Where(a => a.Club != null && a.Club.ClubId == clubId)
            .Select(a => a.Athlete.AthleteId);

        IReadOnlyList<WaitingAthleteClaim> waiting = await GetWaitingAthleteClaimsHandler.LoadAsync(
            dbContext,
            dbContext.Set<AthleteClaim>().Where(c => athletesInClub.Contains(c.AthleteId)),
            cancellationToken);

        List<ClubAdmin> admins = await dbContext.Set<ClubAdmin>()
            .AsNoTracking()
            .Where(a => a.ClubId == clubId && a.EndedOn == null)
            .OrderBy(a => a.AppointedOn)
            .ThenBy(a => a.ClubAdminId)
            .ToListAsync(cancellationToken);

        List<string> usernames = [.. admins.Select(a => a.Username), .. admins.Select(a => a.AppointedBy)];
        Dictionary<string, string> names = await dbContext.Set<User>()
            .Where(u => usernames.Contains(u.Username))
            .Select(u => new { u.Username, u.Firstname, u.Lastname })
            .ToDictionaryAsync(
                u => u.Username,
                u => $"{u.Firstname} {u.Lastname}".Trim(),
                StringComparer.OrdinalIgnoreCase,
                cancellationToken);

        string NameOf(string username) =>
            names.TryGetValue(username, out string? name) && name.Length > 0 ? name : username;

        List<int> adminUserIds = admins.Where(a => a.UserId != null).Select(a => a.UserId!.Value).ToList();

        List<LinkedRow> linked = await dbContext.Set<AthleteClaim>()
            .Where(c => c.Status == AthleteClaimStatus.Approved
                && c.UserId != null
                && !adminUserIds.Contains(c.UserId.Value)
                && athletesInClub.Contains(c.AthleteId))
            .Join(dbContext.Set<User>(), c => c.UserId, u => u.UserId, (c, u) => new { Claim = c, User = u })
            .Join(
                dbContext.Set<Athlete>(),
                x => x.Claim.AthleteId,
                a => a.AthleteId,
                (x, a) => new LinkedRow(
                    x.User.UserId,
                    x.Claim.AthleteClaimId,
                    x.User.Firstname,
                    x.User.Lastname,
                    x.User.Username,
                    x.User.Email,
                    a.Slug,
                    a.Firstname + " " + a.Lastname,
                    a.DateOfBirth))
            .ToListAsync(cancellationToken);

        DateOnly today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        IReadOnlyList<ClubUpcomingMeet> upcomingMeets = await ClubUpcomingMeets.LoadAsync(dbContext, clubId, today, cancellationToken);
        NextRegistrationOpening? nextOpening = await ClubUpcomingMeets.NextOpeningAsync(dbContext, today, cancellationToken);

        // The requests "Næstu mót" counts: the lifter is in the club on the meet date and the meet is open today.
        IReadOnlyList<WaitingNominationRequestRow> requestRows = await WaitingNominationRequests.LoadAsync(dbContext, today, cancellationToken);
        List<WaitingNominationRequest> waitingRequests = requestRows
            .Where(r => r.ClubId == clubId && r.IsOpen)
            .Select(r => r.Request)
            .ToList();

        return new ClubAdminPanel(
            club.ClubId,
            club.Slug,
            club.Title,
            waiting,
            admins
                .Select(a => new ClubAdminMember(
                    a.UserId!.Value,
                    NameOf(a.Username),
                    a.AppointedOn,
                    NameOf(a.AppointedBy),
                    a.UserId == access.Caller.UserId))
                .ToList(),
            linked
                .Select(l => new ClubLinkedUser(
                    l.UserId,
                    l.ClaimId,
                    $"{l.Firstname} {l.Lastname}".Trim() is { Length: > 0 } fullName ? fullName : l.Username,
                    l.Email,
                    l.AthleteSlug,
                    l.AthleteName,
                    l.DateOfBirth is { Year: > 0 } date ? date.Year : null))
                .OrderBy(l => l.Name, StringComparer.Create(new System.Globalization.CultureInfo("is-IS"), ignoreCase: true))
                .ToList(),
            upcomingMeets,
            nextOpening,
            waitingRequests);
    }

    private sealed record class LinkedRow(
        int UserId,
        int ClaimId,
        string? Firstname,
        string? Lastname,
        string Username,
        string? Email,
        string AthleteSlug,
        string AthleteName,
        DateOnly? DateOfBirth);
}
