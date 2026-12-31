using System.Globalization;

namespace KRAFT.Results.WebApi.Features.Platforms.Live;

// The IPF rules a weight typed at the table may break (docs/ipf-technical-rules-2026.md § 6.1, § 6.2; DOMAIN.md § Rule
// warnings). Breaking one is a warning the table may confirm, never a refusal.
internal static class WeightRules
{
    internal const decimal Step = 2.5m;

    // A record attempt must be at least 0.5 kg above the current record (docs/ipf-technical-rules-2026.md § 6.2).
    internal const decimal RecordMargin = 0.5m;

    internal static BrokenRule OpenerChangedTwice { get; } = new("OpenerChangedTwice", "Opnun hefur þegar verið breytt.");

    internal static BrokenRule OpenerTooLate { get; } = new("OpenerTooLate", "Of seint að breyta opnun.");

    internal static BrokenRule ThirdChangedAgain { get; } = new("ThirdChangedAgain", "Ekki má breyta 3. tilraun aftur.");

    internal static BrokenRule ChangedAfterBarReady { get; } = new("ChangedAfterBarReady", "Ekki má breyta þyngd eftir að stöngin er tilbúin.");

    // The rules whose confirmation lets an attempt fall below an earlier round or above a later one.
    internal static IReadOnlySet<string> OrderCodes { get; } = new HashSet<string>(StringComparer.Ordinal) { "TooSmallStep", "LighterThanFailed", "HeavierThanLater" };

    internal static BrokenRule NotMultiple(decimal weight) =>
        new("NotMultiple", $"{Kg(weight)} er ekki margfeldi af 2,5 kg.");

    internal static BrokenRule TooSmallStep(decimal weight, decimal good) =>
        new("TooSmallStep", $"{Kg(weight)} er minna en 2,5 kg yfir gildri tilraun, {Kg(good)}.");

    internal static BrokenRule LighterThanFailed(decimal weight, decimal failed) =>
        new("LighterThanFailed", $"{Kg(weight)} er léttara en síðasta tilraun, {Kg(failed)}.");

    internal static BrokenRule HeavierThanLater(decimal weight, short round, decimal later) =>
        new("HeavierThanLater", $"{Kg(weight)} er þyngra en {round}. tilraun, {Kg(later)}.");

    internal static BrokenRule SavedAttemptChanged(short round) =>
        new("SavedAttemptChanged", $"Ekki má breyta {round}. tilraun eftir að hún er skráð.");

    internal static BrokenRule LighterThanBar(decimal weight, decimal bar) =>
        new("LighterThanBar", $"{Kg(weight)} er léttara en síðasta þyngd á stönginni, {Kg(bar)}.");

    internal static bool IsMultiple(decimal weight) => weight % Step == 0;

    internal static string Kg(decimal weight) => weight.ToString("0.0#", CultureInfo.InvariantCulture).Replace('.', ',');

    // The progression rules against the latest earlier judged attempt of the lift: at least 2.5 kg above a good lift,
    // no lighter than a failed one. A record attempt is exempt from the 2.5 kg steps, not from going lighter.
    internal static BrokenRule? AgainstEarlier(decimal weight, decimal earlierWeight, bool earlierGood, bool isRecordAttempt)
    {
        if (earlierGood && weight < earlierWeight + Step && !(isRecordAttempt && weight >= earlierWeight))
        {
            return TooSmallStep(weight, earlierWeight);
        }

        return !earlierGood && weight < earlierWeight ? LighterThanFailed(weight, earlierWeight) : null;
    }
}
