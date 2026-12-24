using KRAFT.Results.Contracts.Clubs;
using KRAFT.Results.Contracts.Users;
using KRAFT.Results.WebApi.Features.Athletes;
using KRAFT.Results.WebApi.Features.Athletes.Claims;
using KRAFT.Results.WebApi.Features.Athletes.ClubHistory;
using KRAFT.Results.WebApi.Features.Clubs;
using KRAFT.Results.WebApi.Features.Clubs.ClubAdmins;
using KRAFT.Results.WebApi.ValueObjects;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Users.GetEditDetails;

internal sealed class GetUserEditDetailsHandler(ResultsDbContext dbContext)
{
    public async Task<UserEditDetails?> Handle(int userId, CancellationToken cancellationToken)
    {
        UserEditDetails? user = await dbContext.Set<User>()
            .Where(x => x.UserId == userId)
            .Select(x => new UserEditDetails(
                x.Firstname!,
                x.Lastname!,
                x.Email,
                x.UserRoles.Select(ur => ur.Role.RoleName).ToList(),
                dbContext.Set<ClubAdmin>()
                    .Where(a => a.UserId == x.UserId && a.EndedOn == null)
                    .Select(a => (int?)a.ClubId)
                    .FirstOrDefault(),
                Array.Empty<ClubOption>(),
                null,
                null,
                null))
            .FirstOrDefaultAsync(cancellationToken);

        if (user is null)
        {
            return null;
        }

        List<ClubOption> icelandicClubs = await dbContext.Set<Club>()
            .Where(c => c.Country == Country.Iceland)
            .OrderBy(c => c.Title)
            .Select(c => new ClubOption(c.ClubId, c.Title))
            .ToListAsync(cancellationToken);

        Athlete? athlete = await dbContext.GetLinkedAthleteWithClubHistoryAsync(userId, cancellationToken);

        if (athlete is null)
        {
            return user with { IcelandicClubs = icelandicClubs };
        }

        ClubTimeline timeline = ClubTimeline.Of(athlete.ClubHistory);
        DateOnly today = CurrentClub.Today();
        int? clubToday = timeline.ClubIdOn(today);

        return user with
        {
            IcelandicClubs = icelandicClubs,
            LinkedAthleteName = $"{athlete.Firstname} {athlete.Lastname}",
            LinkedAthleteClubId = clubToday is int clubId && timeline.StaysIn(clubId, today) ? clubId : null,
            LinkedAthleteNextSwitch = timeline.NextSwitchAfter(today),
        };
    }
}
