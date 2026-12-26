using KRAFT.Results.WebApi.Features.Athletes.ClubHistory;
using KRAFT.Results.WebApi.Features.Users;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Athletes.Claims;

// The people behind a page of claims, read in two queries instead of one per row.
internal sealed class AthleteClaimRows
{
    private readonly Dictionary<int, ClaimUser> _users;
    private readonly Dictionary<int, ClaimAthlete> _athletes;

    private AthleteClaimRows(Dictionary<int, ClaimUser> users, Dictionary<int, ClaimAthlete> athletes)
    {
        _users = users;
        _athletes = athletes;
    }

    internal static async Task<AthleteClaimRows> LoadAsync(DbContext dbContext, IReadOnlyCollection<AthleteClaim> claims, CancellationToken cancellationToken)
    {
        List<int> userIds = claims.Where(c => c.UserId != null).Select(c => c.UserId!.Value).Distinct().ToList();
        List<int> athleteIds = claims.Select(c => c.AthleteId).Distinct().ToList();

        Dictionary<int, ClaimUser> users = await dbContext.Set<User>()
            .Where(u => userIds.Contains(u.UserId))
            .Select(u => new ClaimUser(u.UserId, u.Firstname, u.Lastname, u.Email, u.IsSelfRegistered))
            .ToDictionaryAsync(u => u.UserId, cancellationToken);

        Dictionary<int, ClaimAthlete> athletes = await dbContext.Set<Athlete>()
            .Where(a => athleteIds.Contains(a.AthleteId))
            .WithCurrentClub(CurrentClub.Today())
            .Select(x => new ClaimAthlete(
                x.Athlete.AthleteId,
                x.Athlete.Slug,
                x.Athlete.Firstname + " " + x.Athlete.Lastname,
                x.Athlete.DateOfBirth,
                x.Club != null ? x.Club.ClubId : null,
                x.Club != null ? x.Club.TitleFull : null))
            .ToDictionaryAsync(a => a.AthleteId, cancellationToken);

        return new AthleteClaimRows(users, athletes);
    }

    internal ClaimAthlete AthleteOf(AthleteClaim claim) => _athletes[claim.AthleteId];

    // A deleted user's claim keeps only the username it was made with.
    internal string UserNameOf(AthleteClaim claim) =>
        claim.UserId is int id && _users.TryGetValue(id, out ClaimUser? user) && user.FullName is { Length: > 0 } fullName
            ? fullName
            : claim.Username;

    internal string? UserEmailOf(AthleteClaim claim) =>
        claim.UserId is int id && _users.TryGetValue(id, out ClaimUser? user) ? user.Email : null;

    internal bool UserIsSelfRegisteredOf(AthleteClaim claim) =>
        claim.UserId is int id && _users.TryGetValue(id, out ClaimUser? user) && user.IsSelfRegistered;

    internal sealed record class ClaimUser(int UserId, string? Firstname, string? Lastname, string? Email, bool IsSelfRegistered)
    {
        internal string FullName => $"{Firstname} {Lastname}".Trim();
    }

    internal sealed record class ClaimAthlete(int AthleteId, string Slug, string Name, DateOnly? DateOfBirth, int? ClubId, string? Club)
    {
        internal int? BirthYear => DateOfBirth is { Year: > 0 } date ? date.Year : null;
    }
}
