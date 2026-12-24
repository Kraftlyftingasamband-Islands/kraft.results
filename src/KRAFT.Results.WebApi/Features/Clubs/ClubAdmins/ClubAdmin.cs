using KRAFT.Results.WebApi.Features.Users;

namespace KRAFT.Results.WebApi.Features.Clubs.ClubAdmins;

internal sealed class ClubAdmin
{
    internal const int UsernameMaxLength = 50;

    // For EF Core
    private ClubAdmin()
    {
    }

    public int ClubAdminId { get; private set; }

    public int? UserId { get; private set; }

    public string Username { get; private set; } = null!;

    public int ClubId { get; private set; }

    public DateTime AppointedOn { get; private set; }

    public string AppointedBy { get; private set; } = null!;

    public DateTime? EndedOn { get; private set; }

    public string? EndedBy { get; private set; }

    internal static ClubAdmin Appoint(User user, Club club, User appointer) =>
        new()
        {
            UserId = user.UserId,
            Username = user.Username,
            ClubId = club.ClubId,
            AppointedOn = DateTime.UtcNow,
            AppointedBy = appointer.Username,
        };

    internal void End(User ender)
    {
        if (EndedOn is not null)
        {
            return;
        }

        EndedOn = DateTime.UtcNow;
        EndedBy = ender.Username;
    }
}
