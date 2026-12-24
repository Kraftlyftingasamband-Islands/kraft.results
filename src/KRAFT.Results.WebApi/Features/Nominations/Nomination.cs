using KRAFT.Results.WebApi.Features.Users;

namespace KRAFT.Results.WebApi.Features.Nominations;

// A club's registration of a lifter for a meet, before the weigh-in (DOMAIN.md § Registration).
// It stores no club: the club is the one the lifter's history gives on the meet's start date.
internal sealed class Nomination
{
    internal const int UsernameMaxLength = 50;

    // For EF Core
    private Nomination()
    {
    }

    public int NominationId { get; private set; }

    public int MeetId { get; private set; }

    public int AthleteId { get; private set; }

    public int AgeCategoryId { get; private set; }

    public int WeightCategoryId { get; private set; }

    public DateTime RegisteredOn { get; private set; }

    public string RegisteredBy { get; private set; } = null!;

    public DateTime? WithdrawnOn { get; private set; }

    public string? WithdrawnBy { get; private set; }

    public DateTime? ChangedOn { get; private set; }

    public string? ChangedBy { get; private set; }

    internal bool IsActive => WithdrawnOn is null;

    internal static Nomination Register(User registrar, int meetId, int athleteId, int ageCategoryId, int weightCategoryId, DateTime now) =>
        new()
        {
            MeetId = meetId,
            AthleteId = athleteId,
            AgeCategoryId = ageCategoryId,
            WeightCategoryId = weightCategoryId,
            RegisteredOn = now,
            RegisteredBy = registrar.Username,
        };

    internal void Change(User changer, int ageCategoryId, int weightCategoryId, DateTime now)
    {
        AgeCategoryId = ageCategoryId;
        WeightCategoryId = weightCategoryId;
        ChangedOn = now;
        ChangedBy = changer.Username;
    }

    internal void Withdraw(User withdrawer, DateTime now)
    {
        WithdrawnOn = now;
        WithdrawnBy = withdrawer.Username;
    }
}
