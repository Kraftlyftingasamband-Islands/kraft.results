using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Athletes.Claims;
using KRAFT.Results.WebApi.Features.Clubs;
using KRAFT.Results.WebApi.Features.Clubs.ClubAdmins;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Athletes.ClubHistory;

// A club admin's athlete stays in the club they administer, today and at every later recorded date
// (DOMAIN.md § Club admin).
internal static class ClubAdminAthleteRule
{
    internal static async Task<Result> CheckClubAdminStaysAsync(
        this ResultsDbContext dbContext,
        Athlete athlete,
        ClubTimeline after,
        CancellationToken cancellationToken)
    {
        Appointment? appointment = await dbContext.Set<ClubAdmin>()
            .Where(a => a.EndedOn == null
                && dbContext.Set<AthleteClaim>().Any(c => c.UserId == a.UserId
                    && c.AthleteId == athlete.AthleteId
                    && c.Status == AthleteClaimStatus.Approved))
            .Select(a => new Appointment(
                a.ClubId,
                dbContext.Set<Club>().Where(c => c.ClubId == a.ClubId).Select(c => c.Title).First()))
            .FirstOrDefaultAsync(cancellationToken);

        if (appointment is null || after.StaysIn(appointment.ClubId, CurrentClub.Today()))
        {
            return Result.Success();
        }

        return Result.Failure(ClubHistoryErrors.AthleteIsClubAdmin($"{athlete.Firstname} {athlete.Lastname}", appointment.ClubTitle));
    }

    private sealed record class Appointment(int ClubId, string ClubTitle);
}
