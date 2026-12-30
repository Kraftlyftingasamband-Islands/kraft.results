using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Platforms;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.Features.WeightCategories;

namespace KRAFT.Results.WebApi.Features.Nominations;

// A club's registration of a lifter for a meet, before the weigh-in (DOMAIN.md § Registration).
// It stores no club: the club is the one the lifter's history gives on the meet's start date.
internal sealed class Nomination
{
    internal const int UsernameMaxLength = 50;

    internal const int RemovalReasonMaxLength = 200;

    internal const int DeclineReasonMaxLength = 200;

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

    // A lifter's request to be registered ("Beiðni um skráningu"); the same row becomes the registration when answered
    // with approval. Until then RegisteredOn/RegisteredBy hold the request's time and requester.
    public DateTime? RequestedOn { get; private set; }

    public string? RequestedBy { get; private set; }

    public DateTime? ApprovedOn { get; private set; }

    public string? ApprovedBy { get; private set; }

    public DateTime? DeclinedOn { get; private set; }

    public string? DeclinedBy { get; private set; }

    // Set when the club declined the request; the lifter sees it.
    public string? DeclineReason { get; private set; }

    // Drawn by the meet's operators (DOMAIN.md § Lot number); kept on a withdrawn row but free for others.
    public int? LotNo { get; private set; }

    // The group the lifter lifts in (DOMAIN.md § Groups and platforms); null until placed.
    public int? LiftingGroupId { get; private set; }

    // Rack settings for the loaders (DOMAIN.md § Weigh-in), equal to those of the lifter's participation; they outlive
    // it, so a lifter weighed in again has them back. Changed only through ChangeRackSettings.
    public int? SquatRackHeight { get; private set; }

    public SquatRackPosition? SquatRackPosition { get; private set; }

    public string? SquatNote { get; private set; }

    public int? BenchRackHeight { get; private set; }

    public int? BenchSafetyHeight { get; private set; }

    public int? BenchBlocksCm { get; private set; }

    public string? BenchNote { get; private set; }

    public bool BenchLiftOff { get; private set; } = true;

    // A registration: not withdrawn and either made directly or an approved request (DOMAIN.md § Registration).
    internal bool IsActive => WithdrawnOn is null && (RequestedOn is null || ApprovedOn is not null);

    // A request nobody has answered or withdrawn; past the registration deadline it has lapsed ("Rann út").
    internal bool IsUnansweredRequest => WithdrawnOn is null && RequestedOn is not null && ApprovedOn is null;

    internal bool HasParticipation => ParticipationId is not null;

    internal LotNumber? Lot => LotNo is int lotNo ? LotNumber.FromStored(lotNo) : null;

    internal LifterRackSettings RackSettings => LifterRackSettings.FromStored(
        new RackSettings(SquatRackHeight, SquatRackPosition, SquatNote, BenchRackHeight, BenchSafetyHeight, BenchBlocksCm, BenchNote, BenchLiftOff));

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

    internal static Nomination Request(
        User requester,
        int meetId,
        int athleteId,
        int ageCategoryId,
        int weightCategoryId,
        DateTime now) =>
        new()
        {
            MeetId = meetId,
            AthleteId = athleteId,
            AgeCategoryId = ageCategoryId,
            WeightCategoryId = weightCategoryId,
            RegisteredOn = now,
            RegisteredBy = requester.Username,
            RequestedOn = now,
            RequestedBy = requester.Username,
        };

    // Turns an unanswered request into the registration, keeping who asked and when.
    internal Result Approve(
        User answerer,
        int ageCategoryId,
        int weightCategoryId,
        DateTime now,
        bool registeredAfterDeadline = false,
        bool hasBoardExemption = false)
    {
        if (!IsUnansweredRequest)
        {
            return NominationErrors.RequestNotWaiting;
        }

        AgeCategoryId = ageCategoryId;
        WeightCategoryId = weightCategoryId;
        ApprovedOn = now;
        ApprovedBy = answerer.Username;
        RegisteredOn = now;
        RegisteredBy = answerer.Username;
        RegisteredAfterDeadline = registeredAfterDeadline;
        HasBoardExemption = hasBoardExemption;
        return Result.Success();
    }

    internal Result Decline(User answerer, string? reason, DateTime now)
    {
        if (!IsUnansweredRequest)
        {
            return NominationErrors.RequestNotWaiting;
        }

        string? trimmed = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();

        if (trimmed is { Length: > DeclineReasonMaxLength })
        {
            return NominationErrors.DeclineReasonTooLong;
        }

        Withdraw(answerer, now);
        DeclinedOn = now;
        DeclinedBy = answerer.Username;
        DeclineReason = trimmed;
        return Result.Success();
    }

    internal Result WithdrawRequest(User requester, DateTime now)
    {
        if (!IsUnansweredRequest)
        {
            return NominationErrors.RequestNotWaiting;
        }

        Withdraw(requester, now);
        return Result.Success();
    }

    // The lifter changes the classes of their own waiting request; who asked and when stay as they were.
    internal Result ChangeRequest(User requester, int ageCategoryId, int weightCategoryId, DateTime now)
    {
        if (!IsUnansweredRequest)
        {
            return NominationErrors.RequestNotWaiting;
        }

        Change(requester, ageCategoryId, weightCategoryId, now);
        return Result.Success();
    }

    // IPF technical rules § 5 items 4 and 6: a lifter weighs in only in the nominated weight class.
    internal bool Admits(WeightCategory weightCategory) => weightCategory.WeightCategoryId == WeightCategoryId;

    internal void AssignLot(LotNumber? lot) => LotNo = lot?.Value;

    internal void PlaceIn(int? liftingGroupId) => LiftingGroupId = liftingGroupId;

    internal void ChangeRackSettings(LifterRackSettings settings)
    {
        SquatRackHeight = settings.SquatRackHeight?.Value;
        SquatRackPosition = settings.SquatRackPosition;
        SquatNote = settings.SquatNote?.Value;
        BenchRackHeight = settings.BenchRackHeight?.Value;
        BenchSafetyHeight = settings.BenchSafetyHeight?.Value;
        BenchBlocksCm = settings.BenchBlocksCm?.Value;
        BenchNote = settings.BenchNote?.Value;
        BenchLiftOff = settings.BenchLiftOff;
    }

    // A lifter whose class changes leaves the group: it was made for the old class.
    internal void Change(User changer, int ageCategoryId, int weightCategoryId, DateTime now)
    {
        if (ageCategoryId != AgeCategoryId || weightCategoryId != WeightCategoryId)
        {
            LiftingGroupId = null;
        }

        AgeCategoryId = ageCategoryId;
        WeightCategoryId = weightCategoryId;
        ChangedOn = now;
        ChangedBy = changer.Username;
    }

    internal void Withdraw(User withdrawer, DateTime now)
    {
        WithdrawnOn = now;
        WithdrawnBy = withdrawer.Username;
        LiftingGroupId = null;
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
