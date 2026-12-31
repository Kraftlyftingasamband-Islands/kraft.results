using System.Data;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Athletes.Claims;
using KRAFT.Results.WebApi.Features.Attempts;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.Features.Participations;
using KRAFT.Results.WebApi.Features.Participations.ResultCascade;
using KRAFT.Results.WebApi.Features.Records;
using KRAFT.Results.WebApi.Features.Records.ComputeRecords;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.Services;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace KRAFT.Results.WebApi.Features.Platforms.Live;

// The table's actions on a running platform (DOMAIN.md § Running a platform). Each saves the platform row, whose row
// version refuses the loser of two actions at once, and is kept as a PlatformAction that undo takes back.
internal sealed class LivePlatformCommands(
    ILogger<LivePlatformCommands> logger,
    ResultsDbContext dbContext,
    LivePlatforms platforms,
    IHttpContextService httpContextService,
    ParticipationResultCascade resultCascade,
    RecordAttemptCheck recordAttempts,
    TimeProvider timeProvider)
{
    private const short LastRound = LiftingOrder.LastRound;

    // Attempts an action took away, whose records are removed with them under the record lock.
    private readonly List<(int ParticipationId, int AttemptId)> _removed = [];

    // "Stöng tilbúin": starts the lifter's minute and holds the current lifter until the lift is marked.
    public Task<Result> BarReadyAsync(string slug, int number, LiftCommand command, CancellationToken cancellationToken) =>
        RunAsync(slug, number, (live, user, now) => Task.FromResult(BarReady(live, command, user, now)), cancellationToken);

    // "Lyfta hafin": stops the lifter's minute.
    public Task<Result> StartLiftAsync(string slug, int number, LiftCommand command, CancellationToken cancellationToken) =>
        RunAsync(slug, number, (live, user, now) => Task.FromResult(StartLift(live, command, user, now)), cancellationToken);

    // "Gild" or "Ógild": records the attempt at the weight the lifter was ordered by, as results typed in afterwards are.
    public Task<Result> MarkAsync(string slug, int number, MarkLiftCommand command, CancellationToken cancellationToken) =>
        RunAsync(slug, number, (live, user, now) => MarkAsync(live, command, user, now, cancellationToken), cancellationToken);

    // A weight for a round still ahead, or an opener typed at the table. Refused only when not above zero or when the
    // round is already marked; a weight that breaks an IPF rule is saved only when confirmed.
    public Task<Result> RequestWeightAsync(string slug, int number, RequestWeightCommand command, CancellationToken cancellationToken)
    {
        if (command.Round is < LiftingOrder.FirstRound or > LastRound)
        {
            return Task.FromResult<Result>(LivePlatformErrors.RoundUnknown);
        }

        if (command.Weight <= 0)
        {
            return Task.FromResult<Result>(LivePlatformErrors.WeightMustBePositive);
        }

        return RunAsync(slug, number, (live, user, now) => RequestWeightAsync(live, command, user, now, cancellationToken), cancellationToken);
    }

    // "Breyta": changes the weight or result of a judged attempt in any lift; it keeps the time it was judged.
    public Task<Result> CorrectAttemptAsync(string slug, int number, CorrectAttemptCommand command, CancellationToken cancellationToken)
    {
        if (command.Weight <= 0)
        {
            return Task.FromResult<Result>(LivePlatformErrors.WeightMustBePositive);
        }

        return RunAsync(slug, number, (live, user, now) => CorrectAttemptAsync(live, command, user, now, cancellationToken), cancellationToken);
    }

    // "Breyta": rack settings, checked as at weigh-in, at any time.
    public Task<Result> CorrectRackAsync(string slug, int number, CorrectRackCommand command, CancellationToken cancellationToken) =>
        RunAsync(slug, number, (live, user, now) => CorrectRackAsync(live, command, user, now, cancellationToken), cancellationToken);

    // "Aukatilraun": takes back a disturbed attempt so the lifter repeats the round (docs/ipf-technical-rules-2026.md § 6.1 (i)).
    public Task<Result> ExtraAttemptAsync(string slug, int number, LiftCommand command, CancellationToken cancellationToken) =>
        RunAsync(slug, number, (live, user, now) => ExtraAttemptAsync(live, command, user, now, cancellationToken), cancellationToken);

    // "Sleppa tilraun": the lifter leaves the current round without an attempt.
    public Task<Result> SkipAsync(string slug, int number, LiftCommand command, CancellationToken cancellationToken) =>
        RunAsync(slug, number, (live, user, now) => Task.FromResult(Skip(live, command, user, now)), cancellationToken);

    // "Hættir keppni": the lifter lifts no more rounds; judged attempts stay.
    public Task<Result> WithdrawAsync(string slug, int number, ParticipantCommand command, CancellationToken cancellationToken) =>
        RunAsync(slug, number, (live, user, now) => Task.FromResult(Withdraw(live, command, user, now)), cancellationToken);

    // "Heldur áfram keppni": takes back "Hættir keppni".
    public Task<Result> ResumeAsync(string slug, int number, ParticipantCommand command, CancellationToken cancellationToken) =>
        RunAsync(slug, number, (live, user, now) => Task.FromResult(Resume(live, command, user, now)), cancellationToken);

    // "Afturkalla": takes back the platform's newest action of the day not yet undone.
    public Task<Result> UndoAsync(string slug, int number, CancellationToken cancellationToken) =>
        RunAsync(slug, number, (live, user, now) => UndoAsync(live, user, now, cancellationToken), cancellationToken);

    private static Result Breaks(List<BrokenRule> rules) =>
        LivePlatformErrors.WeightBreaksRule(string.Join(' ', rules.Select(r => r.Message)));

    private static bool IsThirdWithTwoChanges(LivePlatform live, LiftSlot slot) =>
        slot.Round == LastRound
        && (slot.Discipline == Discipline.Deadlift || (slot.Discipline == Discipline.Bench && live.Key.Meet.Category == MeetCategory.Benchpress));

    // An action of a lifter since moved out of the platform's groups, or whose attempt was since deleted or typed on the
    // results page, no longer bears on the platform and is passed over, so undo is never blocked by it. So is a rack
    // correction with nothing left to restore.
    private static bool CanUndo(LivePlatform live, PlatformAction action)
    {
        if (action.ParticipationId is not int id || live.Find(id) is not Participation participation)
        {
            return false;
        }

        return action switch
        {
            { Kind: PlatformActionKind.CorrectAttempt, Discipline: Discipline discipline, Round: short round } => live.AttemptAt(id, discipline, round) is not null,
            { Kind: PlatformActionKind.ExtraAttempt, Discipline: Discipline discipline, Round: short round } => live.AttemptAt(id, discipline, round) is null,
            { Kind: PlatformActionKind.CorrectRack } => RackBefore(live, action, participation) is not null,
            _ => true,
        };
    }

    // What undo of a rack correction saves, or null when it restores nothing or no longer passes the weigh-in's checks.
    private static LifterRackSettings? RackBefore(LivePlatform live, PlatformAction action, Participation participation)
    {
        RackSettings current = LivePlatform.SettingsOf(participation);
        RackSettings undone = RackCorrection.Of(action).UndoneIn(current);

        if (undone == current)
        {
            return null;
        }

        Result<LifterRackSettings> settings = LifterRackSettings.Create(undone, [.. live.Disciplines]);
        return settings.IsSuccess ? settings.FromResult() : null;
    }

    // Offered in the current group's current lift, for the current round, or for the round just finished while the
    // next has no mark yet. Once a group's last lift of round 3 is marked the platform moves on, so that round stays
    // open until the next mark on the platform.
    private static bool IsExtraAttemptOffered(LivePlatform live, Participation participation, LiftCommand command)
    {
        if (live.Order.Position is OrderPosition position
            && position.Discipline == command.Discipline
            && position.Group.GroupId == participation.LiftingGroupId)
        {
            return command.Round == position.Round
                || (command.Round + 1 == position.Round && live.LastOnTheBar(position) is null);
        }

        return command.Round == LastRound
            && live.LastMark() is Attempt last
            && last.Discipline == command.Discipline
            && last.Round == LastRound
            && live.Find(last.ParticipationId)?.LiftingGroupId == participation.LiftingGroupId;
    }

    private static Attempt? LatestBefore(Participation participation, Discipline discipline, short round) =>
        participation.Attempts.Where(a => a.Discipline == discipline && a.Round < round).MaxBy(a => a.Round);

    private static Attempt? EarliestAfter(Participation participation, Discipline discipline, short round) =>
        participation.Attempts.Where(a => a.Discipline == discipline && a.Round > round).MinBy(a => a.Round);

    // Once the bar is ready, any weight other than the one the lifter is lifting breaks the rule, handed in or given.
    private static bool ChangesBarWeight(LivePlatform live, LiftSlot slot, decimal weight) =>
        live.Platform.Locked == slot
        && live.Order.CurrentSlot == slot
        && live.Order.Current is RoundEntry current
        && current.Weight != weight;

    private void Keep(LivePlatform live, PlatformActionKind kind, LiftSlot? slot, int? participationId, object? oldValue, object? newValue, IReadOnlyCollection<BrokenRule> rules, User user, DateTime now)
    {
        int sessionId = live.SessionOf((slot?.ParticipationId ?? participationId)!.Value);
        dbContext.Set<PlatformAction>().Add(PlatformAction.Create(live.Platform.PlatformId, kind, slot, participationId, sessionId, oldValue, newValue, rules, user.Username, now));
        live.Platform.Touch(now);
    }

    private Result BarReady(LivePlatform live, LiftCommand command, User user, DateTime now)
    {
        Result<RoundEntry> current = live.Current(command.ParticipationId, command.Discipline, command.Round);

        if (current.IsFailure)
        {
            return current.Error;
        }

        PlatformClock before = live.Platform.Clock;
        live.Platform.BarReady(live.Order.CurrentSlot!, now);
        Keep(live, PlatformActionKind.BarReady, live.Order.CurrentSlot, null, before, live.Platform.Clock, [], user, now);
        return Result.Success();
    }

    private Result StartLift(LivePlatform live, LiftCommand command, User user, DateTime now)
    {
        Result<RoundEntry> current = live.Current(command.ParticipationId, command.Discipline, command.Round);

        if (current.IsFailure)
        {
            return current.Error;
        }

        PlatformClock before = live.Platform.Clock;
        Result started = live.Platform.StartLift(live.Order.CurrentSlot!, now);

        if (started.IsFailure)
        {
            return started;
        }

        Keep(live, PlatformActionKind.LiftStarted, live.Order.CurrentSlot, null, before, live.Platform.Clock, [], user, now);
        return Result.Success();
    }

    private async Task<Result> RequestWeightAsync(LivePlatform live, RequestWeightCommand command, User user, DateTime now, CancellationToken cancellationToken)
    {
        if (!live.Disciplines.Contains(command.Discipline))
        {
            return LivePlatformErrors.LiftNotContested;
        }

        if (live.Find(command.ParticipationId) is not Participation participation)
        {
            return PreparationErrors.LifterNotFound;
        }

        if (participation.Attempts.Any(a => a.Discipline == command.Discipline && a.Round == command.Round))
        {
            return LivePlatformErrors.RoundAlreadyMarked;
        }

        LiftSlot slot = new(command.ParticipationId, command.Discipline, command.Round);
        decimal? existing = participation.RequestedWeights.FirstOrDefault(r => r.Discipline == command.Discipline && r.Round == command.Round)?.Weight;
        List<BrokenRule> rules = await WeightRulesAsync(live, participation, slot, command.Weight, cancellationToken);

        if (ChangesBarWeight(live, slot, command.Weight))
        {
            rules.Add(WeightRules.ChangedAfterBarReady);
        }
        else if (existing is decimal saved && saved != command.Weight)
        {
            rules.AddRange(await ChangeRulesAsync(live, participation, slot, now, cancellationToken));
        }

        if (rules.Count > 0 && !command.Confirmed)
        {
            return Breaks(rules);
        }

        participation.RequestWeight(command.Discipline, command.Round, command.Weight, user.Username, now);
        Keep(live, PlatformActionKind.Weight, slot, null, new WeightValue(existing), new WeightValue(command.Weight), rules, user, now);
        return Result.Success();
    }

    // The rules on changing a weight already handed in (docs/ipf-technical-rules-2026.md § 6.1 (j), (l), (m), (n)).
    private async Task<List<BrokenRule>> ChangeRulesAsync(LivePlatform live, Participation participation, LiftSlot slot, DateTime now, CancellationToken cancellationToken)
    {
        int changes = live.ChangesOf(slot);

        if (slot.Round == LiftingOrder.FirstRound)
        {
            List<BrokenRule> rules = [];

            if (changes >= 1)
            {
                rules.Add(WeightRules.OpenerChangedTwice);
            }

            SessionStart? sessionStart = await platforms.SessionStartAsync(live.Key, participation, cancellationToken);

            if (live.IsOpenerLate(participation, slot.Discipline, sessionStart, now))
            {
                rules.Add(WeightRules.OpenerTooLate);
            }

            return rules;
        }

        if (IsThirdWithTwoChanges(live, slot))
        {
            return changes >= 2 ? [WeightRules.ThirdChangedAgain] : [];
        }

        return [WeightRules.SavedAttemptChanged(slot.Round)];
    }

    // The rules on the weight itself: steps of 2.5 kg, progression in the lift, and the rising bar in the round.
    private async Task<List<BrokenRule>> WeightRulesAsync(LivePlatform live, Participation participation, LiftSlot slot, decimal weight, CancellationToken cancellationToken)
    {
        List<BrokenRule> rules = await StepRulesAsync(participation, slot.Discipline, slot.Round, weight, cancellationToken);

        if (live.Order.Position is OrderPosition position
            && position.Discipline == slot.Discipline
            && position.Round == slot.Round
            && participation.LiftingGroupId == position.Group.GroupId
            && live.LastOnTheBar(position) is Attempt bar
            && weight < bar.Weight)
        {
            rules.Add(WeightRules.LighterThanBar(weight, bar.Weight));
        }

        return rules;
    }

    // Steps of 2.5 kg and progression against the latest earlier judged attempt of the lift; a record attempt is exempt
    // from both steps.
    private async Task<List<BrokenRule>> StepRulesAsync(Participation participation, Discipline discipline, short round, decimal weight, CancellationToken cancellationToken)
    {
        List<BrokenRule> rules = [];
        Attempt? earlier = LatestBefore(participation, discipline, round);
        bool needsRecord = !WeightRules.IsMultiple(weight)
            || (earlier is { Good: true } && weight < earlier.Weight + WeightRules.Step && weight >= earlier.Weight);
        bool isRecordAttempt = needsRecord && await recordAttempts.IsRecordAttemptAsync(participation.ParticipationId, discipline, weight, cancellationToken);

        if (!WeightRules.IsMultiple(weight) && !isRecordAttempt)
        {
            rules.Add(WeightRules.NotMultiple(weight));
        }

        if (earlier is not null && WeightRules.AgainstEarlier(weight, earlier.Weight, earlier.Good, isRecordAttempt) is BrokenRule progression)
        {
            rules.Add(progression);
        }

        return rules;
    }

    private async Task<Result> MarkAsync(LivePlatform live, MarkLiftCommand command, User user, DateTime now, CancellationToken cancellationToken)
    {
        Result<RoundEntry> currentResult = live.Current(command.ParticipationId, command.Discipline, command.Round);

        if (currentResult.IsFailure)
        {
            return currentResult.Error;
        }

        RoundEntry current = currentResult.FromResult();
        Participation participation = live.Find(command.ParticipationId)!;
        LiftSlot slot = live.Order.CurrentSlot!;
        PlatformClock before = live.Platform.Clock;

        // The weight IPF gave becomes the round's requested weight, so it shows what was loaded.
        if (current.IsGiven)
        {
            participation.RequestWeight(command.Discipline, command.Round, current.Weight, user.Username, now);
        }

        // A weight the table confirmed against the order of rounds is lifted as confirmed, and so is any later round of
        // the lift once an earlier one was: a round that follows a confirmed lighter one may fall below the round before.
        bool confirmed = live.Actions.Any(a => a.Kind is PlatformActionKind.Weight or PlatformActionKind.CorrectAttempt
            && a.BrokeAny(WeightRules.OrderCodes)
            && a.ParticipationId == slot.ParticipationId
            && a.Discipline == slot.Discipline
            && a.Round <= slot.Round);
        AttemptOrder order = confirmed ? AttemptOrder.Confirmed : AttemptOrder.Checked;
        ResultInputs inputs = await resultCascade.ResolveInputsAsync(participation.MeetId, participation.AthleteId, cancellationToken);
        Result recorded = participation.RecordAttempt(command.Discipline, command.Round, current.Weight, command.Good, user.Username, inputs, judgedAt: now, order);

        if (recorded.IsFailure)
        {
            return recorded;
        }

        live.Platform.Marked(now);
        Keep(live, PlatformActionKind.Mark, slot, null, new MarkUndo(before, current.IsGiven), new AttemptValue(current.Weight, command.Good, now), [], user, now);
        return Result.Success();
    }

    private async Task<Result> CorrectAttemptAsync(LivePlatform live, CorrectAttemptCommand command, User user, DateTime now, CancellationToken cancellationToken)
    {
        if (live.Find(command.ParticipationId) is not Participation participation)
        {
            return PreparationErrors.LifterNotFound;
        }

        if (live.AttemptAt(command.ParticipationId, command.Discipline, command.Round) is not Attempt attempt)
        {
            return LivePlatformErrors.AttemptNotMarked;
        }

        List<BrokenRule> rules = await StepRulesAsync(participation, command.Discipline, command.Round, command.Weight, cancellationToken);

        if (EarliestAfter(participation, command.Discipline, command.Round) is Attempt later && later.Weight < command.Weight)
        {
            rules.Add(WeightRules.HeavierThanLater(command.Weight, later.Round, later.Weight));
        }

        if (rules.Count > 0 && !command.Confirmed)
        {
            return Breaks(rules);
        }

        AttemptValue before = new(attempt.Weight, attempt.Good, attempt.JudgedAt);
        ResultInputs inputs = await resultCascade.ResolveInputsAsync(participation.MeetId, participation.AthleteId, cancellationToken);
        Result updated = participation.UpdateAttempt(attempt, command.Weight, command.Good, user.Username, inputs, AttemptOrder.Confirmed);

        if (updated.IsFailure)
        {
            return updated;
        }

        LiftSlot slot = new(command.ParticipationId, command.Discipline, command.Round);
        Keep(live, PlatformActionKind.CorrectAttempt, slot, null, before, new AttemptValue(command.Weight, command.Good, attempt.JudgedAt), rules, user, now);
        return Result.Success();
    }

    // Rack settings go on the participation and on the lifter's registration, if any, in the same save.
    private async Task ChangeRackAsync(LivePlatform live, Participation participation, LifterRackSettings settings, User user, CancellationToken cancellationToken)
    {
        PreparationEntities entities = await PreparationEntities.LoadAsync(dbContext, live.Key.Meet.MeetId, [participation.AthleteId], cancellationToken);
        entities.ChangeRackSettings(participation.AthleteId, settings, user.Username);
    }

    // Only the named settings are changed, so one changed elsewhere while the dialog was open stays.
    private async Task<Result> CorrectRackAsync(LivePlatform live, CorrectRackCommand command, User user, DateTime now, CancellationToken cancellationToken)
    {
        if (live.Find(command.ParticipationId) is not Participation participation)
        {
            return PreparationErrors.LifterNotFound;
        }

        IReadOnlyList<RackSetting> changed = command.Changed ?? [];
        Result<RackSettingsChange> change = RackSettingsChange.Create(changed, command.Settings ?? RackSettings.None, [.. live.Disciplines]);

        if (change.IsFailure)
        {
            return change.Error;
        }

        if (changed.Count == 0)
        {
            return Result.Success();
        }

        RackSettings before = LivePlatform.SettingsOf(participation);
        PreparationEntities entities = await PreparationEntities.LoadAsync(dbContext, live.Key.Meet.MeetId, [participation.AthleteId], cancellationToken);
        entities.ChangeRackSettings(participation.AthleteId, change.FromResult(), user.Username);
        Keep(live, PlatformActionKind.CorrectRack, null, participation.ParticipationId, before, LivePlatform.SettingsOf(participation), [], user, now);
        return Result.Success();
    }

    private async Task<Result> ExtraAttemptAsync(LivePlatform live, LiftCommand command, User user, DateTime now, CancellationToken cancellationToken)
    {
        if (live.Find(command.ParticipationId) is not Participation participation)
        {
            return PreparationErrors.LifterNotFound;
        }

        if (live.AttemptAt(command.ParticipationId, command.Discipline, command.Round) is not Attempt attempt)
        {
            return LivePlatformErrors.AttemptNotMarked;
        }

        if (!IsExtraAttemptOffered(live, participation, command))
        {
            return LivePlatformErrors.ExtraAttemptNotAllowed;
        }

        LiftSlot slot = new(command.ParticipationId, command.Discipline, command.Round);
        bool atOnce = IsThirdWithTwoChanges(live, slot)
            || await recordAttempts.IsRecordAttemptAsync(participation.ParticipationId, command.Discipline, attempt.Weight, cancellationToken);
        AttemptValue before = new(attempt.Weight, attempt.Good, attempt.JudgedAt);

        await RemoveAsync(participation, attempt, cancellationToken);
        Keep(live, PlatformActionKind.ExtraAttempt, slot, null, before, new ExtraAttemptValue(atOnce), [], user, now);
        return Result.Success();
    }

    private Result Skip(LivePlatform live, LiftCommand command, User user, DateTime now)
    {
        LiftSlot slot = new(command.ParticipationId, command.Discipline, command.Round);

        if (live.Order.Position is not OrderPosition position
            || position.Discipline != command.Discipline
            || position.Round != command.Round)
        {
            return LivePlatformErrors.SkipNotAllowed;
        }

        RoundEntry? entry = live.Order.Round.FirstOrDefault(e => e.Lifter.ParticipationId == command.ParticipationId);

        if (entry is null && live.Order.MissingOpeners.All(m => m.ParticipationId != command.ParticipationId))
        {
            return LivePlatformErrors.SkipNotAllowed;
        }

        PlatformClock before = live.Platform.Clock;

        if (live.Platform.Locked?.ParticipationId == command.ParticipationId)
        {
            live.Platform.Marked(now);
        }

        Keep(live, PlatformActionKind.Skip, slot, null, before, new SkipValue(entry?.Weight), [], user, now);
        return Result.Success();
    }

    private Result Withdraw(LivePlatform live, ParticipantCommand command, User user, DateTime now)
    {
        if (live.Find(command.ParticipationId) is null)
        {
            return PreparationErrors.LifterNotFound;
        }

        if (live.IsWithdrawn(command.ParticipationId))
        {
            return LivePlatformErrors.AlreadyWithdrawn;
        }

        PlatformClock before = live.Platform.Clock;

        if (live.Platform.Locked?.ParticipationId == command.ParticipationId)
        {
            live.Platform.Marked(now);
        }

        Keep(live, PlatformActionKind.Withdraw, null, command.ParticipationId, before, null, [], user, now);
        return Result.Success();
    }

    private Result Resume(LivePlatform live, ParticipantCommand command, User user, DateTime now)
    {
        if (live.Find(command.ParticipationId) is null)
        {
            return PreparationErrors.LifterNotFound;
        }

        if (!live.IsWithdrawn(command.ParticipationId))
        {
            return LivePlatformErrors.NotWithdrawn;
        }

        Keep(live, PlatformActionKind.Resume, null, command.ParticipationId, null, null, [], user, now);
        return Result.Success();
    }

    // Undo restores what the action's OldValue holds; a restored attempt passes the order rule as confirmed.
    private async Task<Result> UndoAsync(LivePlatform live, User user, DateTime now, CancellationToken cancellationToken)
    {
        PlatformAction? action = live.Actions.LastOrDefault(a => a.CreatedAt >= now.Date && CanUndo(live, a));

        if (action is null)
        {
            return LivePlatformErrors.NothingToUndo;
        }

        Participation participation = live.Find(action.ParticipationId!.Value)!;
        Result restored = action is { Discipline: Discipline discipline, Round: short round }
            ? await UndoLiftActionAsync(live, action, participation, new LiftSlot(participation.ParticipationId, discipline, round), user, now, cancellationToken)
            : await UndoLifterActionAsync(live, action, participation, user, now, cancellationToken);

        if (restored.IsFailure)
        {
            return restored;
        }

        action.Undo(user.Username, now);
        live.Platform.Touch(now);
        return Result.Success();
    }

    private async Task<Result> UndoLiftActionAsync(LivePlatform live, PlatformAction action, Participation participation, LiftSlot slot, User user, DateTime now, CancellationToken cancellationToken)
    {
        switch (action.Kind)
        {
            case PlatformActionKind.Mark:
                MarkUndo mark = action.Old<MarkUndo>();

                if (live.AttemptAt(slot.ParticipationId, slot.Discipline, slot.Round) is Attempt marked)
                {
                    await RemoveAsync(participation, marked, cancellationToken);
                }

                if (mark.SavedGivenWeight)
                {
                    participation.WithdrawRequestedWeight(slot.Discipline, slot.Round);
                }

                live.Platform.Restore(mark.Clock, now);
                return Result.Success();
            case PlatformActionKind.Weight:
                if (action.Old<WeightValue>().Weight is decimal weight)
                {
                    participation.RequestWeight(slot.Discipline, slot.Round, weight, user.Username, now);
                }
                else
                {
                    participation.WithdrawRequestedWeight(slot.Discipline, slot.Round);
                }

                return Result.Success();
            case PlatformActionKind.BarReady or PlatformActionKind.LiftStarted or PlatformActionKind.Skip:
                live.Platform.Restore(action.Old<PlatformClock>(), now);
                return Result.Success();
            case PlatformActionKind.ExtraAttempt:
                AttemptValue taken = action.Old<AttemptValue>();
                ResultInputs inputs = await resultCascade.ResolveInputsAsync(participation.MeetId, participation.AthleteId, cancellationToken);
                return participation.RecordAttempt(slot.Discipline, slot.Round, taken.Weight, taken.Good, user.Username, inputs, taken.JudgedAt, AttemptOrder.Confirmed);
            case PlatformActionKind.CorrectAttempt:
                Attempt corrected = live.AttemptAt(slot.ParticipationId, slot.Discipline, slot.Round)!;
                AttemptValue previous = action.Old<AttemptValue>();
                ResultInputs correctionInputs = await resultCascade.ResolveInputsAsync(participation.MeetId, participation.AthleteId, cancellationToken);
                return participation.UpdateAttempt(corrected, previous.Weight, previous.Good, user.Username, correctionInputs, AttemptOrder.Confirmed);
            default:
                return await UndoLifterActionAsync(live, action, participation, user, now, cancellationToken);
        }
    }

    private async Task<Result> UndoLifterActionAsync(LivePlatform live, PlatformAction action, Participation participation, User user, DateTime now, CancellationToken cancellationToken)
    {
        switch (action.Kind)
        {
            case PlatformActionKind.Withdraw:
                live.Platform.Restore(action.Old<PlatformClock>(), now);
                return Result.Success();
            case PlatformActionKind.CorrectRack:
                await ChangeRackAsync(live, participation, RackBefore(live, action, participation)!, user, cancellationToken);
                return Result.Success();
            default:
                return Result.Success();
        }
    }

    private async Task RemoveAsync(Participation participation, Attempt attempt, CancellationToken cancellationToken)
    {
        ResultInputs inputs = await resultCascade.ResolveInputsAsync(participation.MeetId, participation.AthleteId, cancellationToken);
        _removed.Add((participation.ParticipationId, attempt.AttemptId));
        participation.RemoveAttempt(attempt, inputs);
    }

    private async Task<Result> RunAsync(
        string slug,
        int number,
        Func<LivePlatform, User, DateTime, Task<Result>> action,
        CancellationToken cancellationToken)
    {
        Result<LivePlatformKey> key = await platforms.FindAsync(slug, number, cancellationToken);

        if (key.IsFailure)
        {
            return key.Error;
        }

        Result<User> userResult = await dbContext.GetUserAsync(httpContextService, cancellationToken);

        if (userResult.IsFailure)
        {
            return userResult.Error;
        }

        LivePlatform live = await platforms.LoadAsync(key.FromResult(), track: true, cancellationToken);
        Result result = await action(live, userResult.FromResult(), timeProvider.GetUtcNow().UtcDateTime);

        if (result.IsFailure)
        {
            return result;
        }

        try
        {
            if (_removed.Count == 0)
            {
                await dbContext.SaveChangesAsync(cancellationToken);
            }
            else
            {
                await SaveRemovingRecordsAsync(cancellationToken);
            }
        }
        catch (DbUpdateConcurrencyException)
        {
            return LivePlatformErrors.Changed;
        }
        catch (Exception ex) when (SerializableTransaction.IsDeadlock(ex))
        {
            return LivePlatformErrors.Changed;
        }

        logger.LogInformation("Platform {PlatformId} of meet {MeetId} changed", live.Platform.PlatformId, live.Key.Meet.MeetId);
        return Result.Success();
    }

    // As DeleteAttemptHandler: the records of a removed attempt go in the same transaction under the record lock, and
    // the slots they held are rebuilt after commit.
    private async Task SaveRemovingRecordsAsync(CancellationToken cancellationToken)
    {
        List<int> attemptIds = [.. _removed.Select(r => r.AttemptId)];
        List<SlotKey> revokedSlots = [];
        IExecutionStrategy strategy = dbContext.Database.CreateExecutionStrategy();

        await strategy.ExecuteAsync(async () =>
        {
            await using IDbContextTransaction transaction = await dbContext.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
            await RecordWriteLock.AcquireAsync(dbContext, cancellationToken);

            List<Record> records = await dbContext.Set<Record>()
                .Where(r => r.AttemptId != null && attemptIds.Contains(r.AttemptId.Value))
                .ToListAsync(cancellationToken);
            revokedSlots = [.. records.Select(r => new SlotKey(r.EraId, r.AgeCategoryId, r.WeightCategoryId, r.RecordCategoryId, r.IsRaw)).Distinct()];
            dbContext.Set<Record>().RemoveRange(records);
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        });

        foreach (int participationId in _removed.Select(r => r.ParticipationId).Distinct())
        {
            await resultCascade.RunAsync(CascadeScope.Participation(participationId).AlsoRevoking(revokedSlots), CancellationToken.None);
        }
    }
}
