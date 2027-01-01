using System.Globalization;

namespace KRAFT.Results.Web.Client.Features.Meets.Components.Entry;

// The typed place: null is no place, both as a value and as saved.
internal sealed class PlaceSlot : SaveSlot
{
    internal const string Invalid = "Ekki gilt sæti";

    private const int Min = 1;
    private const int Max = 99;

    internal int? Saved { get; set; }

    internal string? Error => TryGetValue(out _) ? null : Invalid;

    internal override bool IsSaved => TryGetValue(out int? value) && value == Saved;

    // False when the text is not a place. A saved place above the limit, from old data, stays valid until it is changed.
    internal bool TryGetValue(out int? value)
    {
        value = null;

        if (IsEmpty)
        {
            return true;
        }

        if (!int.TryParse(Text, NumberStyles.None, CultureInfo.InvariantCulture, out int place)
            || (place is < Min or > Max && place != Saved))
        {
            return false;
        }

        value = place;
        return true;
    }

    // app.js writes the text the same way when the field is left.
    internal void Type(string text)
    {
        string trimmed = text.Trim();
        string withoutZeros = trimmed.TrimStart('0');
        Text = withoutZeros.Length > 0 && withoutZeros.All(char.IsAsciiDigit) ? withoutZeros : trimmed;
    }

    internal void Show(int? saved)
    {
        Saved = saved;
        Text = saved?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
        Failure = null;
    }
}
