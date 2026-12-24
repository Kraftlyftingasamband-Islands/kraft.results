using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.Features.WeightCategories;

namespace KRAFT.Results.WebApi.Features.Nominations;

// A club's registration of a lifter for a meet, before the weigh-in (DOMAIN.md § Registration).
// It stores no club: the club is the one the lifter's history gives on the meet's start date.
internal sealed class Nomination
{
    internal const int UsernameMaxLength = 50;

    internal const int RemovalReasonMaxLength = 200;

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

    // Set when a global admin registered the lifter after registration closed, so the double fee applies.
    // Fixed when saved: moving the meet later does not change it.
    public bool RegisteredAfterDeadline { get; private set; }

    // Set only when the board's exemption let the lifter past the time-in-club or age rule.
    public bool HasBoardExemption { get; private set; }

    // Set when KRAFT removed the registration ("Fjarlægja"); the club's admins see it.
    public string? RemovalReason { get; private set; }

    // The participation the lifter was weighed in with; cleared by the database when the participation is removed,
    // which puts the lifter back among those waiting for the weigh-in.
    public int? ParticipationId { get; private set; }

    internal bool IsActive => WithdrawnOn is null;

    internal bool HasParticipation => ParticipationId is not null;

    internal static Nomination Register(
        User registrar,
        int meetId,
        int athleteId,
        int ageCategoryId,
        int weightCategoryId,
        DateTime now,
        bool registeredAfterDeadline = false,
        bool hasBoardExemption = false) =>
        new()
        {
            MeetId = meetId,
            AthleteId = athleteId,
            AgeCategoryId = ageCategoryId,
            WeightCategoryId = weightCategoryId,
            RegisteredOn = now,
            RegisteredBy = registrar.Username,
            RegisteredAfterDeadline = registeredAfterDeadline,
            HasBoardExemption = hasBoardExemption,
        };

    // IPF technical rules § 5 items 4 and 6: a lifter weighs in only in the nominated weight class.
    internal bool Admits(WeightCategory weightCategory) => weightCategory.WeightCategoryId == WeightCategoryId;

    internal void AttachTo(int participationId) => ParticipationId = participationId;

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

    internal Result Remove(User remover, string? reason, DateTime now)
    {
        string trimmed = reason?.Trim() ?? string.Empty;

        if (trimmed.Length is 0 or > RemovalReasonMaxLength)
        {
            return NominationErrors.RemovalReasonRequired;
        }

        Withdraw(remover, now);
        RemovalReason = trimmed;
        return Result.Success();
    }
}
