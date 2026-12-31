using System.Globalization;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Platforms;

namespace KRAFT.Results.Web.Client.Features.Platforms;

internal static class OperatorText
{
    internal const string ConnectionLost = "Samband rofið. Ekkert skráist fyrr en það kemst aftur á. Reyni aftur sjálfkrafa.";

    // The order the positions are listed in, which is not the order of the enum numbers.
    internal static IReadOnlyList<SquatRackPosition> Positions { get; } =
        [SquatRackPosition.Straight, SquatRackPosition.In, SquatRackPosition.LeftIn, SquatRackPosition.RightIn];

    internal static string LiftName(Discipline discipline) => discipline switch
    {
        Discipline.Squat => "Hnébeygja",
        Discipline.Bench => "Bekkpressa",
        _ => "Réttstöðulyfta",
    };

    // The wait while it lasts; from its end on, a screen shows what it shows without one.
    internal static PlatformWait? Ongoing(PlatformWait? wait, DateTime now) => wait is not null && now < wait.Until ? wait : null;

    internal static string WaitHeading(PlatformWait wait) => wait switch
    {
        { Kind: PlatformWaitKind.Break } => $"Hlé, {LiftName(wait.Lift).ToLower(CultureInfo.GetCultureInfo("is-IS"))} hefst eftir",
        { SessionNumber: int session } => $"Mótshluti {session}, keppni hefst {About(wait.IsEstimate)}",
        _ => $"Keppni hefst {About(wait.IsEstimate)}",
    };

    // Under a start that has moved later than announced.
    internal static string WasToStart(DateTime announced) => $"átti að hefjast {DisplayFormat.Time(announced)}";

    // A break counts down; a session is announced by its start time.
    internal static string WaitTime(PlatformWait wait, DateTime now) =>
        wait.Kind == PlatformWaitKind.Break ? DisplayFormat.Countdown(wait.Until - now) : DisplayFormat.Time(wait.Until);

    // Openers lock after the time shown, as a later change is warned about (DOMAIN.md § Rule warnings).
    internal static string OpenerDeadline(PlatformWait wait, DateTime now, int? groupNumber)
    {
        string openers = groupNumber is int number ? $"Opnunarþyngdir holls {number}" : "Opnunarþyngdir";

        if (now > wait.OpenersLockAt)
        {
            return $"{openers} eru læstar";
        }

        return wait.Kind == PlatformWaitKind.Break
            ? $"{openers} læsast eftir {DisplayFormat.Countdown(wait.OpenersLockAt - now)}"
            : $"{openers} læsast kl. {DisplayFormat.Time(wait.OpenersLockAt)}";
    }

    // Under the name on a next-weight card: how the round before the one asked for went.
    internal static string LastRound(PendingNextWeight pending)
    {
        string last = pending switch
        {
            { LastWeight: decimal weight, LastGood: bool good } => $"{DisplayFormat.Weight(weight)} var {(good ? "gild" : "ógild")}",
            { LastWeight: decimal weight } => $"{DisplayFormat.Weight(weight)} var sleppt",
            _ => $"{(pending.Round - 1).ToString(CultureInfo.InvariantCulture)}. tilraun var sleppt",
        };

        return $"{pending.Round.ToString(CultureInfo.InvariantCulture)}. tilraun, {last}";
    }

    internal static string Lot(int? lotNo) => lotNo?.ToString(CultureInfo.InvariantCulture) ?? "–";

    internal static string LiftOff(bool liftOff) => liftOff ? "Já" : "Nei";

    internal static string Position(SquatRackPosition? position) => position switch
    {
        SquatRackPosition.In => "Inn",
        SquatRackPosition.Straight => "Bein",
        SquatRackPosition.LeftIn => "Vinstri inn",
        SquatRackPosition.RightIn => "Hægri inn",
        _ => "–",
    };

    // The rack column and the second setting column of the group's table, by lift.
    internal static string RackHeight(RackSettings settings, Discipline discipline) => discipline switch
    {
        Discipline.Squat => Number(settings.SquatRackHeight),
        Discipline.Bench => Number(settings.BenchRackHeight),
        _ => "–",
    };

    internal static string SecondSettingHeading(Discipline discipline) => discipline switch
    {
        Discipline.Squat => "Staða",
        Discipline.Bench => "Öryggi",
        _ => string.Empty,
    };

    internal static string SecondSetting(RackSettings settings, Discipline discipline) => discipline switch
    {
        Discipline.Squat => Position(settings.ShownSquatRackPosition),
        Discipline.Bench => Number(settings.BenchSafetyHeight),
        _ => string.Empty,
    };

    // "Statíf 14, inn" under the current lifter's name; empty for the deadlift and when nothing is given.
    internal static string Settings(RackSettings settings, Discipline discipline)
    {
        List<string> parts = [];

        if (discipline == Discipline.Squat)
        {
            Add(parts, settings.SquatRackHeight, "Statíf");
            if (settings.ShownSquatRackPosition is not null)
            {
                parts.Add(Position(settings.ShownSquatRackPosition).ToLower(CultureInfo.GetCultureInfo("is-IS")));
            }

            AddNote(parts, settings.SquatNote);
        }
        else if (discipline == Discipline.Bench)
        {
            Add(parts, settings.BenchRackHeight, "Statíf");
            Add(parts, settings.BenchSafetyHeight, "öryggi");

            if (settings.BenchBlocksCm is int blocks)
            {
                parts.Add($"blokkir {blocks.ToString(CultureInfo.InvariantCulture)}\u00a0cm");
            }

            AddNote(parts, settings.BenchNote);
        }

        return string.Join(", ", parts);
    }

    internal static string ForCode(string? code) => code switch
    {
        ErrorCodes.MeetsAttemptOutOfOrder => "Tilraunin er ekki í réttri röð",
        ErrorCodes.PlatformsNotCurrent => "Keppandinn er ekki lengur á palli. Skjárinn sýnir nú stöðuna.",
        ErrorCodes.PlatformsChanged => "Annar skjár skráði á sama tíma. Ekkert var skráð.",
        ErrorCodes.PlatformsBarNotReady => "Stöngin hefur ekki verið gerð tilbúin.",
        ErrorCodes.PlatformsRoundAlreadyMarked => "Þessi umferð hefur þegar verið dæmd.",
        ErrorCodes.PlatformsWeightMustBePositive => "Þyngdin verður að vera tala hærri en núll.",
        ErrorCodes.PlatformsMeetNotOngoing => "Mótið er ekki í gangi í dag.",
        ErrorCodes.PlatformsNothingToUndo => "Ekkert er eftir til að afturkalla í dag.",
        ErrorCodes.PlatformsUndoNotNewest => "Staðan hefur breyst. Ekkert var afturkallað.",
        ErrorCodes.PlatformsAttemptNotMarked => "Tilraunin hefur ekki verið dæmd.",
        ErrorCodes.PlatformsExtraAttemptNotAllowed => "Aukatilraun er aðeins gefin í umferðinni sem er í gangi eða þeirri sem var að ljúka.",
        ErrorCodes.PlatformsSkipNotAllowed => "Aðeins keppandi sem á eftir að lyfta í umferðinni getur sleppt henni.",
        ErrorCodes.PlatformsAlreadyWithdrawn => "Keppandinn er þegar hættur keppni.",
        ErrorCodes.PlatformsNotWithdrawn => "Keppandinn er ekki hættur keppni.",
        ErrorCodes.WeighInRackSettingOutOfRange => "Stillingar statífs eru heilar tölur frá 1 til 99.",
        ErrorCodes.WeighInNoteTooLong => "Athugasemd má vera í mesta lagi 100 stafir.",
        _ => "Ekki tókst að skrá. Reyndu aftur.",
    };

    // "Afturkalla" with the action it takes back; the word alone when there is none.
    internal static UndoLabel Undo(PlatformUndoAction? action)
    {
        const string Button = "Afturkalla";

        if (action is null)
        {
            return new UndoLabel(Button, string.Empty, string.Empty);
        }

        string what = action switch
        {
            { Kind: PlatformActionKind.Mark, Good: true } => "Gild",
            { Kind: PlatformActionKind.Mark } => "Ógild",
            { Kind: PlatformActionKind.Weight, Round: 1 } => "Opnun",
            { Kind: PlatformActionKind.Weight } => "Þyngd",
            { Kind: PlatformActionKind.BarReady } => "Stöng tilbúin",
            { Kind: PlatformActionKind.LiftStarted } => "Lyfta hafin",
            { Kind: PlatformActionKind.Skip } => "Sleppa tilraun",
            { Kind: PlatformActionKind.Withdraw } => "Hættir keppni",
            { Kind: PlatformActionKind.Resume } => "Heldur áfram keppni",
            { Kind: PlatformActionKind.ExtraAttempt } => "Aukatilraun",
            { Kind: PlatformActionKind.CorrectAttempt } => "Breytt tilraun",
            { Kind: PlatformActionKind.CorrectRack } => "Statíf",
            _ => throw new ArgumentOutOfRangeException(nameof(action), action.Kind, null),
        };

        return new UndoLabel($"{Button}: {what}, ", action.Name, action.Weight is decimal weight ? $" {DisplayFormat.Weight(weight)}" : string.Empty);
    }

    // "Prenta röð": the group's lifters in round 1 order, by opener then lot number, those without an opener last by lot.
    internal static IEnumerable<PlatformTableRow> PrintOrder(IEnumerable<PlatformTableRow> rows) =>
        rows.OrderBy(r => r.Attempts[0].Weight is null ? 1 : 0)
            .ThenBy(r => r.Attempts[0].Weight)
            .ThenBy(r => r.LotNo is null ? 1 : 0)
            .ThenBy(r => r.LotNo);

    // "um" before a time that can still move, "kl." before one that stands.
    private static string About(bool isEstimate) => isEstimate ? "um" : "kl.";

    private static string Number(int? value) => value?.ToString(CultureInfo.InvariantCulture) ?? "–";

    private static void Add(List<string> parts, int? value, string label)
    {
        if (value is int number)
        {
            parts.Add($"{label} {number.ToString(CultureInfo.InvariantCulture)}");
        }
    }

    private static void AddNote(List<string> parts, string? note)
    {
        if (!string.IsNullOrWhiteSpace(note))
        {
            parts.Add(note);
        }
    }
}
