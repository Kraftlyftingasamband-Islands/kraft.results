namespace KRAFT.Results.Web.Client.Features.Displays;

internal static class DisplayText
{
    internal const string Gone = "Þessi tengill virkar ekki lengur.";
    internal const string ConnectionLost = "Samband rofið";
    internal const string Good = "Gild";
    internal const string Failed = "Ógild";
    internal const string Record = "★ Íslandsmet";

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
}
