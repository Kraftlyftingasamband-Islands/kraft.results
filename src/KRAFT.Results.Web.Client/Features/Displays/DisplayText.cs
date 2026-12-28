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

    private const string Women = "f";

    // "Næst" before a woman, "Næstur" before a man.
    internal static string Next(string gender) => gender == Women ? "Næst" : "Næstur";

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

    internal static string LocksAfter(int lifts) => $"Opnunarþyngdir læsast eftir {Lifts(lifts)}";

    // Icelandic takes the singular after a number ending in 1, except 11: "1 lyftu", "21 lyftu", "11 lyftur".
    private static string Lifts(int count) => count % 10 == 1 && count % 100 != 11 ? $"{count} lyftu" : $"{count} lyftur";
}
