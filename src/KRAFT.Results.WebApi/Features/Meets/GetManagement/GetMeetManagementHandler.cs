using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Athletes;
using KRAFT.Results.WebApi.Features.Athletes.ClubHistory;
using KRAFT.Results.WebApi.Features.Clubs.ClubAdmins;
using KRAFT.Results.WebApi.Features.Nominations;
using KRAFT.Results.WebApi.Features.Platforms;
using KRAFT.Results.WebApi.Services;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Meets.GetManagement;

// The meet bar's links (DOMAIN.md § Meet bar). Roles come from the token, a club admin's club from the database.
internal sealed class GetMeetManagementHandler(ResultsDbContext dbContext, IHttpContextService httpContextService, TimeProvider timeProvider)
{
    private static readonly MeetManagement None = new(false, false, false, [], false, false);

    public async Task<Result<MeetManagement>> Handle(string slug, CancellationToken cancellationToken)
    {
        Meet? meet = await dbContext.Set<Meet>()
            .AsNoTracking()
            .FirstOrDefaultAsync(m => m.Slug == slug, cancellationToken);

        if (meet is null)
        {
            return MeetErrors.MeetNotFound;
        }

        bool isAdmin = httpContextService.IsInRole(MeetOperatorAccess.AdminRole);

        if (meet.IsInternational)
        {
            return isAdmin ? None with { ShowsResultsEntry = true, ShowsEdit = true } : None;
        }

        DateOnly today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        MeetDays days = meet.Days;
        bool operates = isAdmin || httpContextService.IsInRole(MeetOperatorAccess.MeetOperatorRole);

        bool showsPreparation = operates && today <= days.LastDay;

        IReadOnlyList<int> platforms = operates
            ? await dbContext.PlatformLinksAsync(meet.MeetId, days, today, cancellationToken)
            : [];

        return new MeetManagement(
            ShowsRegistrations: await ShowsRegistrationsAsync(meet, isAdmin, cancellationToken),
            ShowsPreparation: showsPreparation,
            ShowsRacks: showsPreparation && meet.Category.HasRackSettings(),
            Platforms: platforms,
            ShowsResultsEntry: isAdmin,
            ShowsEdit: isAdmin);
    }

    // A domestic meet with an opening date, past or ahead, or with a registration the caller may see: any for an
    // admin, the club's own for a club admin. Only whether one exists leaves the server.
    private async Task<bool> ShowsRegistrationsAsync(Meet meet, bool isAdmin, CancellationToken cancellationToken)
    {
        int? clubId = isAdmin ? null : await AdministeredClubIdAsync(cancellationToken);

        if (!isAdmin && clubId is null)
        {
            return false;
        }

        if (meet.RegistrationOpensOn is not null)
        {
            return true;
        }

        IQueryable<Nomination> registrations = dbContext.ActiveNominations().Where(n => n.MeetId == meet.MeetId);

        if (clubId is int club)
        {
            IQueryable<int> inClub = dbContext.Set<Athlete>()
                .WithCurrentClub(meet.Days.StartDate)
                .Where(x => x.Club != null && x.Club.ClubId == club)
                .Select(x => x.Athlete.AthleteId);

            registrations = registrations.Where(n => inClub.Contains(n.AthleteId));
        }

        return await registrations.AnyAsync(cancellationToken);
    }

    private async Task<int?> AdministeredClubIdAsync(CancellationToken cancellationToken)
    {
        if (httpContextService.GetUserId() is not int userId)
        {
            return null;
        }

        ClubAdmin? clubAdmin = await dbContext.GetActiveClubAdminAsync(userId, cancellationToken);
        return clubAdmin?.ClubId;
    }
}
