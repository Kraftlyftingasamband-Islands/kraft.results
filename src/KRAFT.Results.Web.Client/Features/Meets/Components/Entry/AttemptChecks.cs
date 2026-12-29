namespace KRAFT.Results.Web.Client.Features.Meets.Components.Entry;

// The checks on a discipline's three typed rounds, by DOMAIN.md § Results entry.
internal static class AttemptChecks
{
    internal const string Unreadable = "Ekki gild þyngd";

    private const decimal PlateStep = 2.5m;
    private const decimal LargestUsualJump = 50m;

    internal static bool TryRead(string text, out decimal weight) =>
        DisplayFormat.TryParseWeight(text, out weight) && weight > 0;

    // A changed round is compared with every other readable round of its discipline, failed ones included.
    // A saved round is not, so only the field that broke the order is marked.
    internal static string? Error(IReadOnlyList<string> rounds, int index, bool changed)
    {
        string text = rounds[index];

        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        if (!TryRead(text, out decimal weight))
        {
            return Unreadable;
        }

        if (!changed)
        {
            return null;
        }

        for (int other = 0; other < rounds.Count; other++)
        {
            if (other == index || !TryRead(rounds[other], out decimal otherWeight))
            {
                continue;
            }

            if (other < index && otherWeight > weight)
            {
                return $"Lægra en {other + 1}. tilraun ({DisplayFormat.Weight(otherWeight)})";
            }

            if (other > index && otherWeight < weight)
            {
                return $"Hærra en {other + 1}. tilraun ({DisplayFormat.Weight(otherWeight)})";
            }
        }

        return null;
    }

    // The server's order rule run on the rounds as it holds them, so a round is sent only once the server will take it.
    // Failed rounds count; an emptied round is a delete, which the order never refuses.
    internal static bool FitsSavedOrder(IReadOnlyList<AttemptValue?> saved, int index, AttemptValue? value)
    {
        if (value is not { Weight: var weight })
        {
            return true;
        }

        for (int other = 0; other < saved.Count; other++)
        {
            if (other == index || saved[other] is not { Weight: > 0 } otherRound)
            {
                continue;
            }

            if ((other < index && otherRound.Weight > weight) || (other > index && otherRound.Weight < weight))
            {
                return false;
            }
        }

        return true;
    }

    // A jump says more than an odd plate, so it wins when both apply.
    internal static string? Warning(decimal weight, decimal? previousRound)
    {
        if (previousRound is decimal previous && weight - previous > LargestUsualJump)
        {
            return $"{DisplayFormat.Weight(weight - previous)} kg stökk frá síðustu tilraun";
        }

        return weight % PlateStep != 0 ? "Ekki margfeldi af 2,5 kg" : null;
    }
}
