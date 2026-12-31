using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.AgeCategories;
using KRAFT.Results.WebApi.Features.Athletes;
using KRAFT.Results.WebApi.Features.Attempts;
using KRAFT.Results.WebApi.Features.Clubs;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.Features.Participations.ResultCascade;
using KRAFT.Results.WebApi.Features.Platforms;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.Features.WeightCategories;
using KRAFT.Results.WebApi.ValueObjects;

namespace KRAFT.Results.WebApi.Features.Participations;

internal sealed class Participation : AggregateRoot
{
    // For EF Core
    private Participation()
    {
    }

    public int ParticipationId { get; private set; }

    public int AthleteId { get; private set; }

    public int MeetId { get; private set; }

    public BodyWeight Weight { get; private set; } = null!;

    public int WeightCategoryId { get; private set; }

    public int? ClubId { get; private set; }

    public int AgeCategoryId { get; private set; }

    public int Place { get; private set; }

    public bool Disqualified { get; private set; }

    public decimal Squat { get; private set; }

    public decimal Benchpress { get; private set; }

    public decimal Deadlift { get; private set; }

    public decimal Total { get; private set; }

    public decimal Wilks { get; private set; }

    public decimal? Ipfpoints { get; private set; }

    public DateTime CreatedOn { get; private set; }

    public DateTime ModifiedOn { get; private set; }

    public string ModifiedBy { get; private set; } = null!;

    public string CreatedBy { get; private set; } = null!;

    public int LotNo { get; private set; }

    public int? TeamPoints { get; private set; }

    // The group the lifter lifts in (DOMAIN.md § Groups and platforms); null until placed.
    public int? LiftingGroupId { get; private set; }

    // Rack settings for the loaders (DOMAIN.md § Rack settings); null until given, except
    // the lift-off, which is true unless turned down. Changed only through ChangeRackSettings.
    public int? SquatRackHeight { get; private set; }

    public SquatRackPosition? SquatRackPosition { get; private set; }

    public string? SquatNote { get; private set; }

    public int? BenchRackHeight { get; private set; }

    public int? BenchSafetyHeight { get; private set; }

    public int? BenchBlocksCm { get; private set; }

    public string? BenchNote { get; private set; }

    public bool BenchLiftOff { get; private set; } = true;

    public AgeCategory AgeCategory { get; private set; } = null!;

    public Athlete Athlete { get; private set; } = null!;

    public ICollection<Attempt> Attempts { get; } = [];

    public ICollection<RequestedWeight> RequestedWeights { get; } = [];

    public Meet Meet { get; private set; } = null!;

    public Club? Club { get; private set; }

    public WeightCategory WeightCategory { get; private set; } = null!;

    internal LifterRackSettings RackSettings => LifterRackSettings.FromStored(
        new RackSettings(SquatRackHeight, SquatRackPosition, SquatNote, BenchRackHeight, BenchSafetyHeight, BenchBlocksCm, BenchNote, BenchLiftOff));

    internal static Result<Participation> Create(User creator, int athleteId, int meetId, int weightCategoryId, int ageCategoryId, decimal bodyWeight, int? clubId = null)
    {
        if (athleteId <= 0)
        {
            return ParticipationErrors.AthleteIdMustBePositive;
        }

        if (meetId <= 0)
        {
            return ParticipationErrors.MeetIdMustBePositive;
        }

        if (weightCategoryId <= 0)
        {
            return ParticipationErrors.WeightCategoryIdMustBePositive;
        }

        if (ageCategoryId <= 0)
        {
            return ParticipationErrors.AgeCategoryIdMustBePositive;
        }

        Result<BodyWeight> bodyWeightResult = BodyWeight.Create(bodyWeight);

        if (bodyWeightResult.IsFailure)
        {
            return bodyWeightResult.Error;
        }

        Participation participation = new()
        {
            AthleteId = athleteId,
            MeetId = meetId,
            WeightCategoryId = weightCategoryId,
            AgeCategoryId = ageCategoryId,
            Weight = bodyWeightResult.FromResult(),
            ClubId = clubId,
            CreatedOn = DateTime.UtcNow,
            CreatedBy = creator.Username,
        };

        participation.Raise(new ParticipationAddedEvent(participation));

        return participation;
    }

    // 0 means no lot number, as on nearly every old result.
    internal void AssignLot(LotNumber? lot) => LotNo = lot?.Value ?? 0;

    internal void PlaceIn(int? liftingGroupId) => LiftingGroupId = liftingGroupId;

    internal void UpdateDetails(BodyWeight bodyWeight, int ageCategoryId, int weightCategoryId, string modifiedBy)
    {
        bool resultInputsChanged = Weight.Value != bodyWeight.Value || AgeCategoryId != ageCategoryId;
        RankingGroup previous = new(MeetId, WeightCategoryId, AgeCategoryId);

        ModifiedOn = DateTime.UtcNow;
        ModifiedBy = modifiedBy;

        if (resultInputsChanged)
        {
            Weight = bodyWeight;
            AgeCategoryId = ageCategoryId;
            WeightCategoryId = weightCategoryId;
            Raise(new ParticipationDetailsChangedEvent(ParticipationId, previous));
        }
    }

    internal void ChangeRackSettings(LifterRackSettings settings, string modifiedBy)
    {
        SquatRackHeight = settings.SquatRackHeight?.Value;
        SquatRackPosition = settings.SquatRackPosition;
        SquatNote = settings.SquatNote?.Value;
        BenchRackHeight = settings.BenchRackHeight?.Value;
        BenchSafetyHeight = settings.BenchSafetyHeight?.Value;
        BenchBlocksCm = settings.BenchBlocksCm?.Value;
        BenchNote = settings.BenchNote?.Value;
        BenchLiftOff = settings.BenchLiftOff;
        ModifiedOn = DateTime.UtcNow;
        ModifiedBy = modifiedBy;
    }

    // Openers are the requested weights of round 1; a lift left out has its opener withdrawn. A locked one is kept as it
    // is when left out or unchanged, and refuses the whole change otherwise. Reads RequestedWeights: callers must have
    // loaded them. No attempt, total or place changes (docs/adr/0009-requested-weights-stored-apart-from-attempts.md).
    internal Result RequestOpeners(OpeningWeights openers, IReadOnlyCollection<Discipline> locked, string requestedBy)
    {
        const short OpeningRound = 1;
        DateTime now = DateTime.UtcNow;
        List<RequestedWeight> saved = [.. RequestedWeights.Where(r => r.Round == OpeningRound)];

        if (saved.Any(r => locked.Contains(r.Discipline) && openers.ByDiscipline.TryGetValue(r.Discipline, out decimal weight) && weight != r.Weight))
        {
            return WeighInErrors.OpenersLocked;
        }

        foreach (RequestedWeight withdrawn in saved.Where(r => !locked.Contains(r.Discipline) && !openers.ByDiscipline.ContainsKey(r.Discipline)))
        {
            RequestedWeights.Remove(withdrawn);
        }

        foreach ((Discipline discipline, decimal weight) in openers.ByDiscipline)
        {
            RequestWeight(discipline, OpeningRound, weight, requestedBy, now);
        }

        return Result.Success();
    }

    // A weight for round 2 or 3, or an opener typed at the table. Reads RequestedWeights: callers must have loaded them.
    internal void RequestWeight(Discipline discipline, short round, decimal weight, string requestedBy, DateTime now)
    {
        RequestedWeight? existing = RequestedWeights.FirstOrDefault(r => r.Round == round && r.Discipline == discipline);

        if (existing is null)
        {
            RequestedWeights.Add(RequestedWeight.Create(discipline, round, weight, requestedBy, now));
        }
        else
        {
            existing.Change(weight, requestedBy, now);
        }
    }

    // Takes back a weight handed in, so the round is ordered by the weight IPF gives again.
    internal void WithdrawRequestedWeight(Discipline discipline, short round)
    {
        if (RequestedWeights.FirstOrDefault(r => r.Round == round && r.Discipline == discipline) is RequestedWeight existing)
        {
            RequestedWeights.Remove(existing);
        }
    }

    // Only ResultClubSync calls this: the club is a copy of the club history (docs/adr/0006-participation-stores-club-copy.md).
    // Club is not an input to places, points or records, so a change raises no recalculation.
    internal void SetClub(int? clubId)
    {
        ClubId = clubId;
    }

    // Reads Attempts for the order rule: callers must have loaded them.
    internal Result RecordAttempt(
        Discipline discipline,
        short round,
        decimal weight,
        bool good,
        string createdBy,
        ResultInputs inputs,
        DateTime? judgedAt = null,
        AttemptOrder order = AttemptOrder.Checked)
    {
        if (order == AttemptOrder.Checked && !IsInAttemptOrder(discipline, round, weight))
        {
            return MeetErrors.AttemptOutOfOrder;
        }

        Attempt attempt = Attempt.Create(ParticipationId, discipline, round, weight, good, createdBy, judgedAt);
        Attempts.Add(attempt);
        ApplyResultInputs(inputs);
        Raise(new AttemptRecordedEvent(ParticipationId));
        return Result.Success();
    }

    // Reads Attempts for the order rule: callers must have loaded them.
    internal Result UpdateAttempt(Attempt attempt, decimal weight, bool good, string modifiedBy, ResultInputs inputs, AttemptOrder order = AttemptOrder.Checked)
    {
        if (order == AttemptOrder.Checked && !IsInAttemptOrder(attempt.Discipline, attempt.Round, weight))
        {
            return MeetErrors.AttemptOutOfOrder;
        }

        attempt.Update(weight, good, modifiedBy);
        ApplyResultInputs(inputs);
        Raise(new AttemptRecordedEvent(ParticipationId));
        return Result.Success();
    }

    internal void RemoveAttempt(Attempt attempt, ResultInputs inputs)
    {
        Attempts.Remove(attempt);

        if (Attempts.Count > 0)
        {
            ApplyResultInputs(inputs);
            return;
        }

        // With no attempts left the lifter is as newly added: not bombed out, which ApplyResultInputs would report.
        Squat = 0;
        Benchpress = 0;
        Deadlift = 0;
        Total = 0;
        Disqualified = false;
    }

    internal void AssignRanking(Ranking ranking)
    {
        Place = ranking.Place;
        TeamPoints = ranking.TeamPoints;
    }

    // Reads Meet: callers must have loaded it. A place feeds no total, record or point, so no event is raised.
    internal Result SetPlace(TypedPlace place, string modifiedBy)
    {
        if (Meet.CalcPlaces)
        {
            return MeetErrors.PlaceIsAutomatic;
        }

        StoreTypedPlace(place.Value, modifiedBy);
        return Result.Success();
    }

    // Reads Meet: callers must have loaded it.
    internal Result RemovePlace(string modifiedBy)
    {
        if (Meet.CalcPlaces)
        {
            return MeetErrors.PlaceIsAutomatic;
        }

        if (Place != 0)
        {
            StoreTypedPlace(0, modifiedBy);
        }

        return Result.Success();
    }

    internal void ApplyResultInputs(ResultInputs inputs)
    {
        decimal bestSquat = BestGoodLift(Discipline.Squat);
        decimal bestBench = BestGoodLift(Discipline.Bench);
        decimal bestDeadlift = BestGoodLift(Discipline.Deadlift);

        Squat = bestSquat;
        Benchpress = bestBench;
        Deadlift = bestDeadlift;

        decimal total = 0;
        bool bombedOut = false;

        foreach (Discipline discipline in inputs.RequiredDisciplines)
        {
            decimal best = discipline switch
            {
                Discipline.Squat => bestSquat,
                Discipline.Bench => bestBench,
                Discipline.Deadlift => bestDeadlift,
                _ => 0m,
            };

            bombedOut |= best == 0;
            total += best;
        }

        Total = bombedOut ? 0 : total;
        Disqualified = bombedOut || inputs.BannedOnMeetDate;
    }

    internal DateTime? TotalCompletedAt(IEnumerable<Discipline> requiredDisciplines) =>
        PlaceOrder.TotalCompletedAt(
            requiredDisciplines,
            Attempts.Select(a => (a.Discipline, a.Round, a.Weight, a.Good, a.JudgedAt)).ToList());

    private void StoreTypedPlace(int place, string modifiedBy)
    {
        Place = place;
        TeamPoints = null;
        ModifiedOn = DateTime.UtcNow;
        ModifiedBy = modifiedBy;
    }

    private bool IsInAttemptOrder(Discipline discipline, short round, decimal weight)
    {
        foreach (Attempt existing in Attempts)
        {
            if (existing.Discipline != discipline
                || existing.Round < AttemptSlot.MinRound
                || existing.Round > AttemptSlot.MaxRound
                || existing.Weight <= 0)
            {
                continue;
            }

            if ((existing.Round < round && existing.Weight > weight)
                || (existing.Round > round && existing.Weight < weight))
            {
                return false;
            }
        }

        return true;
    }

    private decimal BestGoodLift(Discipline discipline)
    {
        decimal best = 0;

        foreach (Attempt attempt in Attempts)
        {
            if (attempt.Round is >= 1 and <= 3 && attempt.Discipline == discipline && attempt.Good && attempt.Weight > best)
            {
                best = attempt.Weight;
            }
        }

        return best;
    }
}
