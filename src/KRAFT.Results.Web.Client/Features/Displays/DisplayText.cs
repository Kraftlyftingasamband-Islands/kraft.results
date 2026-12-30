using System.Globalization;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.Web.Client.Features.Platforms;

namespace KRAFT.Results.Web.Client.Features.Displays;

internal static class DisplayText
{
    internal const string Gone = "Þessi tengill virkar ekki lengur.";
    internal const string ConnectionLost = "Samband rofið";
    internal const string Good = "Gild";
    internal const string Failed = "Ógild";
    internal const string Record = "★ Íslandsmet";
    internal const string LeftInRound = "Eftir í umferðinni";
    internal const string LiftsUntilTurn = "Lyftur þar til röðin kemur að þér";
    internal const string WeightsIn = "Þyngdir sem eru komnar";
    internal const string Missing = "vantar";
    internal const string LastLift = "Síðasta lyftan á pallinum";
    internal const string GoodLift = "Gild lyfta";
    internal const string FailedLift = "Ógild lyfta";

    private const string Women = "f";

    // "Næst" before a woman, "Næstur" before a man.
    internal static string Next(string gender) => gender == Women ? "Næst" : "Næstur";

    internal static string RecordAttempt(decimal record) => $"★ Reynir við Íslandsmet, nú {DisplayFormat.Weight(record)} kg";

    internal static string PlaceIfGood(int place) => $"Fer í {place}. sæti";

    internal static string WeightClass(string weightClass) => $"{weightClass} kg flokkur";

    internal static string LiftAndRound(Discipline discipline, short round) => $"{OperatorText.LiftName(discipline)}, {round}. tilraun";

    // "Karlar 83 kg, opinn flokkur"; without the age class where places are shared across age classes.
    internal static string RankingGroup(string gender, string weightClass, string? ageClass)
    {
        string heading = $"{gender.ToGenderGroupLabel()} {weightClass} kg";

        if (ageClass is null || ageClass.ToAgeCategoryLabel(gender) is not { Length: > 0 } label)
        {
            return heading;
        }

        return $"{heading}, {char.ToLower(label[0], CultureInfo.CurrentCulture)}{label[1..]}";
    }

    // Smaller type for longer names, so a name of up to 40 characters stays on one line.
    internal static string NameSize(string name) => name.Length switch
    {
        > 30 => "aud-name--xl",
        > 22 => "aud-name--l",
        > 16 => "aud-name--m",
        _ => string.Empty,
    };

    internal static string Round(short round) => $"{round}. umferð";

    internal static string Openers(string lift) => $"{lift}, opnunarþyngdir";

    internal static string GroupOpeners(int groupNumber) => $"Holl {groupNumber}, opnunarþyngdir";

    internal static string GroupAfter(int groupNumber, int lifts) => $"Holl {groupNumber} eftir {Lifts(lifts)}";

    internal static string LateStart(WarmupStart start) =>
        $"Keppni hefst um {DisplayFormat.Time(start.MovedStart)}, {OperatorText.WasToStart(start.AnnouncedStart)}";

    internal static string LocksAfter(int lifts) => $"Opnunarþyngdir læsast eftir {Lifts(lifts)}";

    // Icelandic takes the singular after a number ending in 1, except 11: "1 lyftu", "21 lyftu", "11 lyftur".
    private static string Lifts(int count) => count % 10 == 1 && count % 100 != 11 ? $"{count} lyftu" : $"{count} lyftur";
}
