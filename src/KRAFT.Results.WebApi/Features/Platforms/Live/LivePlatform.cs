using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Enums;
using KRAFT.Results.WebApi.Features.Attempts;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.Features.Participations;

namespace KRAFT.Results.WebApi.Features.Platforms.Live;

// A platform with its groups and lifters, and the order worked out from them.
internal sealed class LivePlatform
{
    private const int OpenerLockLifts = 3;
    private static readonly TimeSpan OpenerLockTime = TimeSpan.FromMinutes(3);

    private readonly Dictionary<int, Participation> _participations;
    private readonly IReadOnlyList<LiftingGroup> _groups;
    private readonly IReadOnlyDictionary<int, LiftingSession> _sessions;
    private readonly List<OrderGroup> _orderGroups;
    private readonly List<OrderLifter> _orderLifters;
    private readonly List<OrderAttempt> _orderAttempts;
    private readonly List<OrderRequest> _orderRequests;

    internal LivePlatform(
        LivePlatformKey key,
        Platform platform,
        IReadOnlyList<LiftingGroup> groups,
        IReadOnlyDictionary<int, LiftingSession> sessions,
        IReadOnlyList<Participation> participations,
        IReadOnlyList<PlatformAction> actions)
    {
        Key = key;
        Platform = platform;
        _groups = [.. groups.OrderBy(g => g.Number)];
        _sessions = sessions;
        _participations = participations.ToDictionary(p => p.ParticipationId);
        Actions = [.. actions.Where(a => !a.IsUndone).OrderBy(a => a.CreatedAt).ThenBy(a => a.PlatformActionId)];
        List<OrderExtra> extras = Actions
            .Where(a => a.Kind == PlatformActionKind.ExtraAttempt && AttemptAt(a.ParticipationId!.Value, a.Discipline!.Value, a.Round!.Value) is null)
            .Select(a => new OrderExtra(a.ParticipationId!.Value, a.Discipline!.Value, a.Round!.Value, a.New<ExtraAttemptValue>().AtOnce))
            .ToList();
        OrderActions = OrderActions.Of(Actions, extras);
        _orderGroups = [.. groups.Select(g => new OrderGroup(g.LiftingGroupId, sessions[g.LiftingSessionId].Number, g.Number))];
        _orderLifters = [.. participations.Select(p => new OrderLifter(p.ParticipationId, p.LiftingGroupId!.Value, p.LotNo, NameOf(p)))];
        _orderAttempts = [.. participations.SelectMany(p => p.Attempts).Select(a => new OrderAttempt(a.ParticipationId, a.Discipline, a.Round, a.Weight, a.Good, a.JudgedAt))];
        _orderRequests = [.. participations.SelectMany(p => p.RequestedWeights.Select(r => new OrderRequest(p.ParticipationId, r.Discipline, r.Round, r.Weight)))];
        Order = LiftingOrder.Build(_orderGroups, Disciplines, _orderLifters, _orderAttempts, _orderRequests, platform.Locked, OrderActions);
    }

    internal LivePlatformKey Key { get; }

    internal Platform Platform { get; }

    internal PlatformOrder Order { get; }

    // The actions of the platform not undone, oldest first.
    internal IReadOnlyList<PlatformAction> Actions { get; }

    internal OrderActions OrderActions { get; }

    internal IReadOnlyList<Discipline> Disciplines => Key.Meet.Category.GetDisciplines();

    // The session whose start the platform waits for: set in round 1 of the session's first lift.
    internal int? SessionBeforeItsFirstLift =>
        Order.Position is OrderPosition position && position.Round == LiftingOrder.FirstRound && position.Discipline == Disciplines.Min()
            ? GroupOf(position.Group.GroupId).LiftingSessionId
            : null;

    // The later session of the same day that the group lifting next is in.
    internal int? LaterSessionOfNextGroup
    {
        get
        {
            if (Order.Position is not OrderPosition position
                || GroupProgress.NextGroup(_orderGroups, Disciplines, _orderLifters, position) is not OrderPosition next
                || next.Group.SessionNumber == position.Group.SessionNumber)
            {
                return null;
            }

            int sessionId = GroupOf(next.Group.GroupId).LiftingSessionId;

            return _sessions[sessionId].Day == _sessions[GroupOf(position.Group.GroupId).LiftingSessionId].Day ? sessionId : null;
        }
    }

    private AttemptClock? CurrentClock =>
        Platform.Locked is LiftSlot locked && locked == Order.CurrentSlot && Platform.BarReadyAt is DateTime startedAt
            ? new AttemptClock(startedAt, Platform.LiftStartedAt)
            : null;

    internal static RackSettings SettingsOf(Participation p) =>
        new(p.SquatRackHeight, p.SquatRackPosition, p.SquatNote, p.BenchRackHeight, p.BenchSafetyHeight, p.BenchBlocksCm, p.BenchNote, p.BenchLiftOff);

    internal Participation? Find(int participationId) => _participations.GetValueOrDefault(participationId);

    internal int SessionOf(int participationId) =>
        _groups.First(g => g.LiftingGroupId == _participations[participationId].LiftingGroupId).LiftingSessionId;

    internal Attempt? AttemptAt(int participationId, Discipline discipline, short round) =>
        Find(participationId)?.Attempts.FirstOrDefault(a => a.Discipline == discipline && a.Round == round);

    internal bool IsWithdrawn(int participationId) => OrderActions.Withdrawn.Contains(participationId);

    internal bool IsSkipped(int participationId, Discipline discipline, short round) =>
        OrderActions.Skips.Any(s => s.ParticipationId == participationId && s.Discipline == discipline && s.Round == round);

    // The newest mark in the current round of the current group's lift: the weight last on the bar.
    internal Attempt? LastOnTheBar(OrderPosition position) =>
        _participations.Values
            .Where(p => p.LiftingGroupId == position.Group.GroupId)
            .SelectMany(p => p.Attempts)
            .Where(a => a.Discipline == position.Discipline && a.Round == position.Round && a.JudgedAt is not null)
            .MaxBy(a => a.JudgedAt);

    // The newest mark anywhere on the platform.
    internal Attempt? LastMark() =>
        _participations.Values
            .SelectMany(p => p.Attempts)
            .Where(a => a.JudgedAt is not null)
            .MaxBy(a => a.JudgedAt);

    // Changes typed at the table to a weight already handed in for the round.
    internal int ChangesOf(LiftSlot slot) =>
        Actions.Count(a => a.Kind == PlatformActionKind.Weight
            && a.ParticipationId == slot.ParticipationId
            && a.Discipline == slot.Discipline
            && a.Round == slot.Round
            && a.Old<WeightValue>().Weight is decimal old
            && old != a.New<WeightValue>().Weight);

    // An opener may be changed until three minutes before the session starts for its first group's first lift; for that
    // group's later lifts, until three minutes before the break after the previous lift ends; for any other group, until
    // the group before it has three lifts or fewer left in that lift (docs/ipf-technical-rules-2026.md § 6.1 (j),
    // DOMAIN.md § Rule warnings). A group with no lifter still competing is passed over. A session without a start sets
    // no deadline.
    internal bool IsOpenerLate(Participation participation, Discipline discipline, SessionStart? sessionStart, DateTime now)
    {
        LiftingGroup group = GroupOf(participation.LiftingGroupId!.Value);
        List<LiftingGroup> session = SessionGroups(group.LiftingSessionId);
        List<LiftingGroup> lifting = [.. session.Where(g => g == group || IsCompeting(g))];
        List<Discipline> lifts = [.. Disciplines.Order()];
        int index = lifting.IndexOf(group);
        int liftIndex = lifts.IndexOf(discipline);

        if (index > 0)
        {
            return LiftsLeft(lifting[index - 1].LiftingGroupId, discipline) <= OpenerLockLifts;
        }

        if (liftIndex > 0 && lifting.Any(g => LiftsLeft(g.LiftingGroupId, lifts[liftIndex - 1]) > 0))
        {
            return false;
        }

        return now > LiftStartsAt(session, lifting.Count, liftIndex, sessionStart?.At) - OpenerLockTime;
    }

    // The action "Afturkalla" takes back: the newest made on the current UTC date that can still be undone.
    internal PlatformAction? ActionToUndo(DateTime now) => Actions.LastOrDefault(a => a.CreatedAt >= now.Date && CanUndo(a));

    // What undo of a rack correction saves, or null when it restores nothing or no longer passes the weigh-in's checks.
    internal LifterRackSettings? RackBefore(PlatformAction action, Participation participation)
    {
        RackSettings current = SettingsOf(participation);
        RackSettings undone = RackCorrection.Of(action).UndoneIn(current);

        if (undone == current)
        {
            return null;
        }

        Result<LifterRackSettings> settings = LifterRackSettings.Create(undone, [.. Disciplines]);
        return settings.IsSuccess ? settings.FromResult() : null;
    }

    // Offered in the current group's current lift, for the current round, or for the round just finished while the
    // next has no mark yet. Once a group's last lift of round 3 is marked the platform moves on, so that round stays
    // open until the next mark on the platform.
    internal bool IsExtraAttemptOffered(Participation participation, Discipline discipline, short round)
    {
        if (Order.Position is OrderPosition position
            && position.Discipline == discipline
            && position.Group.GroupId == participation.LiftingGroupId)
        {
            return round == position.Round
                || (round + 1 == position.Round && LastOnTheBar(position) is null);
        }

        return round == LiftingOrder.LastRound
            && LastMark() is Attempt last
            && last.Discipline == discipline
            && last.Round == LiftingOrder.LastRound
            && Find(last.ParticipationId)?.LiftingGroupId == participation.LiftingGroupId;
    }

    // The press must name the current lifter, lift and round, so two screens cannot act on the same lift twice.
    internal Result<RoundEntry> Current(int participationId, Discipline discipline, short round)
    {
        if (Order.CurrentSlot != new LiftSlot(participationId, discipline, round))
        {
            return LivePlatformErrors.NotCurrent;
        }

        return Order.Current!;
    }

    internal PlatformState ToState(DateTime now, SessionStart? sessionStart)
    {
        OrderPosition? position = Order.Position;
        AttemptClock? clock = CurrentClock;

        return new PlatformState(
            Key.Meet.Slug,
            Key.Meet.Title,
            Platform.Number,
            position is null ? null : new PlatformPosition(position.Group.Number, position.Group.SessionNumber, position.Discipline, position.Round),
            Order.Current is RoundEntry current ? ToLifter(current) : null,
            clock,
            [.. Order.Round.Skip(1).Select(ToLifter)],
            [.. Order.NextRound.Select(e => new NextRoundWeight(e.Lifter.ParticipationId, e.Lifter.Name, e.Weight))],
            [.. Order.MissingOpeners.Select(l => new MissingOpener(l.ParticipationId, l.Name, position!.Round))],
            [.. Order.PendingWeights.Select(p => new PendingNextWeight(p.Lifter.ParticipationId, p.Lifter.Name, p.Discipline, p.Round, p.LastWeight, p.LastGood, p.GivenWeight, p.MarkedAt))],
            position is null ? [] : Rows(position.Group.GroupId, position.Discipline, position),
            OtherGroups(position),
            Disciplines,
            now,
            Wait(sessionStart, now),
            ActionToUndo(now) is PlatformAction action ? ToUndoAction(action) : null,
            position is null ? [] : CurrentSessionGroups(position));
    }

    // What the venue's displays show (DOMAIN.md § Displays). The record and the place a good lift would give are worked
    // out by the caller, as they need lifters and records beyond the platform.
    internal DisplayState ToDisplay(DateTime now, DisplayStarts starts, decimal? currentRecord, int? placeIfGood)
    {
        OrderPosition? position = Order.Position;
        AttemptClock? clock = CurrentClock;
        DisplayLifter? current = null;
        List<DisplayUpcomingLifter> upcoming = [];
        bool isWaiting = false;
        PlatformWait? wait = Wait(starts.Awaited, now);

        if (position is not null && Order.Current is RoundEntry entry)
        {
            Participation lifter = _participations[entry.Lifter.ParticipationId];
            current = ToDisplayLifter(lifter, entry.Weight, position.Discipline, position.Round, isCurrent: true, currentRecord, placeIfGood);
            upcoming = Upcoming(entry, position, now);
            isWaiting = clock is null && !_participations.Values
                .Where(p => p.LiftingGroupId == position.Group.GroupId)
                .SelectMany(p => p.Attempts)
                .Any(a => a.Discipline == position.Discipline);
        }

        DisplayMark? lastMark = LastMark() is Attempt mark && Find(mark.ParticipationId) is Participation marked
            ? new DisplayMark(ToDisplayLifter(marked, mark.Weight, mark.Discipline, mark.Round, isCurrent: false, currentRecord: null, placeIfGood: null), mark.Good, mark.JudgedAt!.Value)
            : null;

        DisplayNextLifter? next = upcoming.Count > 0 ? new DisplayNextLifter(upcoming[0].ParticipationId, upcoming[0].Name, upcoming[0].Gender, upcoming[0].Weight) : null;
        DisplayWarmup? warmup = position is null ? null : Warmup(position, wait is not null, starts.NextGroup);

        // Before the platform's first lift and once it is finished, the board is empty.
        List<DisplayRow> rows = position is null || lastMark is null || (current is null && wait is null) ? [] : DisplayRows(position.Group.GroupId);

        return new DisplayState(Key.Meet.Title, Platform.Number, current, isWaiting, clock, next, lastMark, warmup, now, upcoming, Disciplines, Key.Meet.CalcPlaces, rows, wait);
    }

    private static string NameOf(Participation participation) => $"{participation.Athlete.Firstname} {participation.Athlete.Lastname}";

    private static int? Lot(int lotNo) => lotNo > 0 ? lotNo : null;

    private static DisplayLifter ToDisplayLifter(
        Participation participation,
        decimal weight,
        Discipline discipline,
        short round,
        bool isCurrent,
        decimal? currentRecord,
        int? placeIfGood)
    {
        List<DisplayAttemptMark> attempts = [];

        for (short r = LiftingOrder.FirstRound; r <= LiftingOrder.LastRound; r++)
        {
            Attempt? attempt = participation.Attempts.FirstOrDefault(a => a.Discipline == discipline && a.Round == r);
            attempts.Add(new DisplayAttemptMark(r, attempt?.Good, isCurrent && r == round));
        }

        return new DisplayLifter(
            participation.ParticipationId,
            NameOf(participation),
            participation.Athlete.Gender.Value,
            participation.Club?.Title,
            participation.Club?.TitleShort,
            participation.Club?.LogoImageFilename,
            participation.WeightCategory.Title,
            discipline,
            round,
            weight,
            attempts,
            currentRecord,
            placeIfGood,
            SettingsOf(participation));
    }

    // An action of a lifter since moved out of the platform's groups, or whose attempt was since deleted or typed on the
    // results page, no longer bears on the platform and is passed over, so undo is never blocked by it. So is a rack
    // correction with nothing left to restore.
    private bool CanUndo(PlatformAction action)
    {
        if (action.ParticipationId is not int id || Find(id) is not Participation participation)
        {
            return false;
        }

        return action switch
        {
            { Kind: PlatformActionKind.CorrectAttempt, Discipline: Discipline discipline, Round: short round } => AttemptAt(id, discipline, round) is not null,
            { Kind: PlatformActionKind.ExtraAttempt, Discipline: Discipline discipline, Round: short round } => AttemptAt(id, discipline, round) is null,
            { Kind: PlatformActionKind.CorrectRack } => RackBefore(action, participation) is not null,
            _ => true,
        };
    }

    private PlatformUndoAction ToUndoAction(PlatformAction action)
    {
        AttemptValue? attempt = action.Kind is PlatformActionKind.Mark or PlatformActionKind.CorrectAttempt ? action.New<AttemptValue>() : null;
        decimal? weight = action.Kind == PlatformActionKind.Weight ? action.New<WeightValue>().Weight : attempt?.Weight;
        return new PlatformUndoAction(action.PlatformActionId, action.Kind, NameOf(_participations[action.ParticipationId!.Value]), action.Round, weight, attempt?.Good);
    }

    // The group's lifters by ranking group (DOMAIN.md § Result modes), in weight class order, then by stored place;
    // those without a place follow by total and lot.
    private List<DisplayRow> DisplayRows(int groupId)
    {
        bool byAgeClass = Key.Meet.ResultModeId != (int)ResultMode.AgeCategoriesAndOpen;

        return _participations.Values
            .Where(p => p.LiftingGroupId == groupId)
            .OrderBy(p => p.WeightCategory.Gender.Value)
            .ThenBy(p => p.WeightCategory.MinWeight)
            .ThenBy(p => p.WeightCategoryId)
            .ThenBy(p => byAgeClass ? p.AgeCategoryId : 0)
            .ThenBy(p => p.Place > 0 ? 0 : 1)
            .ThenBy(p => p.Place)
            .ThenByDescending(p => p.Total)
            .ThenBy(p => p.LotNo > 0 ? 0 : 1)
            .ThenBy(p => p.LotNo)
            .ThenBy(p => p.ParticipationId)
            .Select(p => new DisplayRow(
                p.ParticipationId,
                Lot(p.LotNo),
                NameOf(p),
                p.Athlete.Gender.Value,
                p.Club?.TitleShort,
                p.WeightCategory.Title,
                byAgeClass ? p.AgeCategory.Slug : null,
                [.. Disciplines.SelectMany(d => Cells(p, d).Select(c => new DisplayRowAttempt(d, c.Round, c.Skipped ? null : c.Weight, c.Good)))],
                p.Total,
                p.Place))
            .ToList();
    }

    private List<PlatformAttemptCell> Cells(Participation participation, Discipline discipline)
    {
        List<PlatformAttemptCell> cells = [];

        for (short round = LiftingOrder.FirstRound; round <= LiftingOrder.LastRound; round++)
        {
            Attempt? attempt = participation.Attempts.FirstOrDefault(a => a.Discipline == discipline && a.Round == round);
            RequestedWeight? requested = participation.RequestedWeights.FirstOrDefault(r => r.Discipline == discipline && r.Round == round);

            cells.Add(attempt is not null
                ? new PlatformAttemptCell(round, attempt.Weight, attempt.Good)
                : new PlatformAttemptCell(round, requested?.Weight, null, IsSkipped(participation.ParticipationId, discipline, round)));
        }

        return cells;
    }

    // The two lifters after the current one: the order as it stands once the current lift is marked, then once the
    // next is marked too, with the weight IPF gives to whoever has handed in none. Either may be in the next round,
    // group or lift, and may be the current lifter again; fewer when the order runs out.
    private List<DisplayUpcomingLifter> Upcoming(RoundEntry current, OrderPosition position, DateTime now)
    {
        const int Count = 2;
        List<DisplayUpcomingLifter> upcoming = [];
        List<OrderAttempt> marked = [.. _orderAttempts];
        RoundEntry entry = current;
        OrderPosition at = position;

        while (upcoming.Count < Count)
        {
            marked.Add(new OrderAttempt(entry.Lifter.ParticipationId, at.Discipline, at.Round, entry.Weight, Good: true, JudgedAt: now));
            PlatformOrder after = LiftingOrder.Build(_orderGroups, Disciplines, _orderLifters, marked, _orderRequests, locked: null, OrderActions);

            if (after.Current is not RoundEntry next || after.Position is not OrderPosition nextAt)
            {
                break;
            }

            Participation lifter = _participations[next.Lifter.ParticipationId];
            upcoming.Add(new DisplayUpcomingLifter(next.Lifter.ParticipationId, next.Lifter.Name, lifter.Athlete.Gender.Value, next.Weight, nextAt.Discipline, SettingsOf(lifter)));
            entry = next;
            at = nextAt;
        }

        return upcoming;
    }

    private PlatformLifter ToLifter(RoundEntry entry) =>
        new(entry.Lifter.ParticipationId, entry.Lifter.Name, Lot(entry.Lifter.LotNo), entry.Weight, entry.IsGiven, SettingsOf(_participations[entry.Lifter.ParticipationId]));

    private List<PlatformTableRow> Rows(int groupId, Discipline discipline, OrderPosition? position) =>
        ByLot(groupId)
            .Select(p => new PlatformTableRow(
                p.ParticipationId,
                Lot(p.LotNo),
                NameOf(p),
                Cells(p, discipline),
                SettingsOf(p),
                IsWithdrawn(p.ParticipationId),
                [.. p.Attempts.OrderBy(a => a.Discipline).ThenBy(a => a.Round).Select(a => new PlatformMarkedAttempt(a.Discipline, a.Round, a.Weight, a.Good, IsExtraAttemptOffered(p, a.Discipline, a.Round)))],
                OpenersOf(p, position)))
            .ToList();

    // The lifts in which the lifter's opener can still be changed in "Breyta": those with no judged or skipped round 1,
    // except the lift the lifter's group is lifting now, whose weights are changed in the table.
    private List<PlatformOpener> OpenersOf(Participation p, OrderPosition? position)
    {
        if (position is null || IsWithdrawn(p.ParticipationId))
        {
            return [];
        }

        return
        [
            .. Disciplines.Order()
                .Where(d => !(p.LiftingGroupId == position.Group.GroupId && d == position.Discipline))
                .Where(d => AttemptAt(p.ParticipationId, d, LiftingOrder.FirstRound) is null && !IsSkipped(p.ParticipationId, d, LiftingOrder.FirstRound))
                .Select(d => new PlatformOpener(d, p.RequestedWeights.FirstOrDefault(r => r.Discipline == d && r.Round == LiftingOrder.FirstRound)?.Weight)),
        ];
    }

    // Every other group with a lifter, so its openers can be changed and its attempts corrected ("Breyta"). A group
    // without a judged attempt waits for the meet's first lift.
    private List<PlatformOtherGroup> OtherGroups(OrderPosition? position) =>
        _groups
            .Where(g => g.LiftingGroupId != position?.Group.GroupId)
            .OrderBy(g => _sessions[g.LiftingSessionId].Number)
            .ThenBy(g => g.Number)
            .Where(g => _participations.Values.Any(p => p.LiftingGroupId == g.LiftingGroupId))
            .Select(g =>
            {
                List<Attempt> marked = _participations.Values.Where(p => p.LiftingGroupId == g.LiftingGroupId).SelectMany(p => p.Attempts).ToList();
                Discipline lift = marked.Count > 0 ? marked.Max(a => a.Discipline) : Disciplines.Order().First();
                return new PlatformOtherGroup(g.Number, _sessions[g.LiftingSessionId].Number, lift, Rows(g.LiftingGroupId, lift, position));
            })
            .ToList();

    // The current session's groups with a lifter, for the printed order sheets.
    private List<PlatformSessionGroup> CurrentSessionGroups(OrderPosition position) =>
        SessionGroups(GroupOf(position.Group.GroupId).LiftingSessionId)
            .Select(g => new PlatformSessionGroup(g.Number, SessionLifters(g.LiftingGroupId)))
            .Where(g => g.Lifters.Count > 0)
            .ToList();

    private List<PlatformSessionLifter> SessionLifters(int groupId) =>
        ByLot(groupId)
            .Select(p => new PlatformSessionLifter(
                p.ParticipationId,
                Lot(p.LotNo),
                NameOf(p),
                SettingsOf(p),
                IsWithdrawn(p.ParticipationId),
                [.. Disciplines.Order().Select(d => new PlatformSessionLift(d, Cells(p, d)))]))
            .ToList();

    private IEnumerable<Participation> ByLot(int groupId) =>
        _participations.Values
            .Where(p => p.LiftingGroupId == groupId)
            .OrderBy(p => p.LotNo > 0 ? 0 : 1)
            .ThenBy(p => p.LotNo)
            .ThenBy(p => p.ParticipationId);

    // What the platform waits for before a lift begins: round 1 of the lift for the first group of its session, until
    // somebody lifts or skips in it or the bar is made ready (DOMAIN.md § Running a platform). Of the current time only
    // the date counts, so an open screen runs the wait out by itself.
    private PlatformWait? Wait(SessionStart? sessionStart, DateTime now)
    {
        if (Order.Position is not OrderPosition position || position.Round != LiftingOrder.FirstRound || CurrentClock is not null)
        {
            return null;
        }

        LiftingGroup group = GroupOf(position.Group.GroupId);
        List<LiftingGroup> session = SessionGroups(group.LiftingSessionId);
        List<LiftingGroup> competing = [.. session.Where(IsCompeting)];

        if (competing.FirstOrDefault() != group || HasBegun(session, position.Discipline))
        {
            return null;
        }

        int liftIndex = Disciplines.Order().ToList().IndexOf(position.Discipline);
        LiftingSession liftingSession = _sessions[group.LiftingSessionId];

        if (liftIndex == 0 && liftingSession.Day != DateOnly.FromDateTime(now))
        {
            return null;
        }

        if (LiftStartsAt(session, competing.Count, liftIndex, sessionStart?.At) is not DateTime until)
        {
            return null;
        }

        // A break counts from the last mark, so only a session's start can have moved.
        SessionStart? moved = liftIndex == 0 && sessionStart?.Moved is not null ? sessionStart : null;

        return new PlatformWait(
            liftIndex == 0 ? PlatformWaitKind.BeforeSession : PlatformWaitKind.Break,
            position.Discipline,
            _sessions.Count > 1 ? liftingSession.Number : null,
            until,
            until - OpenerLockTime,
            moved?.Announced,
            moved?.Moved?.IsEstimate ?? false);
    }

    // When a session's lift begins: the session's start for its first lift, and for a later one the break after the last
    // mark of the lift before. Null while neither is known.
    private DateTime? LiftStartsAt(List<LiftingGroup> session, int groupsLifting, int liftIndex, DateTime? sessionStart)
    {
        if (liftIndex <= 0)
        {
            return sessionStart;
        }

        Discipline previous = Disciplines.Order().ElementAt(liftIndex - 1);
        DateTime? lastMark = LiftersOf(session)
            .SelectMany(p => p.Attempts)
            .Where(a => a.Discipline == previous)
            .Max(a => a.JudgedAt);

        return lastMark + SessionTimeline.BreakBetweenLifts(groupsLifting);
    }

    private bool HasBegun(List<LiftingGroup> session, Discipline discipline) =>
        LiftersOf(session).Any(p => p.Attempts.Any(a => a.Discipline == discipline)
            || OrderActions.Skips.Any(s => s.ParticipationId == p.ParticipationId && s.Discipline == discipline));

    private LiftingGroup GroupOf(int groupId) => _groups.First(g => g.LiftingGroupId == groupId);

    private List<LiftingGroup> SessionGroups(int sessionId) => [.. _groups.Where(g => g.LiftingSessionId == sessionId)];

    private IEnumerable<Participation> LiftersOf(List<LiftingGroup> session) =>
        _participations.Values.Where(p => session.Any(g => g.LiftingGroupId == p.LiftingGroupId));

    private bool IsCompeting(LiftingGroup group) =>
        _participations.Values.Any(p => p.LiftingGroupId == group.LiftingGroupId && !IsWithdrawn(p.ParticipationId));

    private int LiftsLeft(int groupId, Discipline discipline) =>
        GroupProgress.LiftsLeft(groupId, discipline, _orderLifters, _orderAttempts, OrderActions);

    // What the warm-up display shows (DOMAIN.md § Displays).
    private DisplayWarmup Warmup(OrderPosition position, bool isPlatformWaiting, SessionStart? nextGroupStart)
    {
        List<Discipline> lifts = [.. Disciplines.Order()];
        int liftsLeft = LiftsLeft(position.Group.GroupId, position.Discipline);
        OrderPosition? nextGroup = GroupProgress.NextGroup(_orderGroups, Disciplines, _orderLifters, position);
        Discipline? nextLift = lifts.SkipWhile(l => l != position.Discipline).Skip(1).Cast<Discipline?>().FirstOrDefault();

        // A later group of the same session and lift may change openers until the group before it has three lifts or fewer
        // left (docs/ipf-technical-rules-2026.md § 6.1 (j)); the first group of a session or lift has a deadline in time.
        int untilLock = liftsLeft - OpenerLockLifts;
        bool locksByLifts = nextGroup is not null
            && nextGroup.Discipline == position.Discipline
            && nextGroup.Group.SessionNumber == position.Group.SessionNumber;

        List<WarmupLifter> leftInRound = [.. Order.Round.Skip(1).Select((e, i) => new WarmupLifter(e.Lifter.Name, e.Weight, i + 1))];
        List<WarmupWeight> nextRound = [.. Order.NextRound.Select(e => new WarmupWeight(e.Lifter.Name, e.Weight, e.Weight is null ? OwedSince(e.Lifter) : null))];

        return new DisplayWarmup(
            position.Group.Number,
            position.Discipline,
            position.Round,
            leftInRound,
            nextRound,
            position.Round == LiftingOrder.LastRound && nextLift is Discipline lift ? Openers(position.Group, lift) : null,
            nextGroup is null ? null : Openers(nextGroup.Group, nextGroup.Discipline),
            liftsLeft,
            locksByLifts && untilLock is >= 1 and <= OpenerLockLifts ? untilLock : null,
            lifts.Count == 1,
            isPlatformWaiting ? Openers(position.Group, position.Discipline) : null,
            nextGroupStart?.Moved is MovedStart late ? new WarmupStart(late.Start, nextGroupStart.Announced) : null);
    }

    private DateTime? OwedSince(OrderLifter lifter) =>
        Order.PendingWeights.FirstOrDefault(p => p.Lifter.ParticipationId == lifter.ParticipationId)?.MarkedAt;

    // The group's openers for a lift, lightest first, then by lot; withdrawn lifters left out, those without one last.
    private WarmupOpeners Openers(OrderGroup group, Discipline discipline)
    {
        List<WarmupWeight> lifters = _participations.Values
            .Where(p => p.LiftingGroupId == group.GroupId && !IsWithdrawn(p.ParticipationId))
            .Select(p => (Lifter: p, Opener: p.RequestedWeights.FirstOrDefault(r => r.Discipline == discipline && r.Round == LiftingOrder.FirstRound)?.Weight))
            .OrderBy(x => x.Opener is null ? 1 : 0)
            .ThenBy(x => x.Opener)
            .ThenBy(x => x.Lifter.LotNo > 0 ? 0 : 1)
            .ThenBy(x => x.Lifter.LotNo)
            .ThenBy(x => x.Lifter.ParticipationId)
            .Select(x => new WarmupWeight(NameOf(x.Lifter), x.Opener, null))
            .ToList();

        return new WarmupOpeners(group.Number, discipline, lifters);
    }
}
