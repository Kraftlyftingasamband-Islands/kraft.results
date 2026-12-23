namespace KRAFT.Results.Web.Client.Features.Meets.Components.Entry;

// One attempt field: what is typed in it and what the server last confirmed.
internal sealed class EntrySlot
{
    internal string Text { get; set; } = string.Empty;

    internal bool Good { get; set; } = true;

    internal AttemptValue? Saved { get; set; }

    internal SaveFailure? Failure { get; set; }

    // A failure only matters while the field still holds a value the server has not confirmed.
    internal SaveFailure? UnsavedFailure => IsSaved ? null : Failure;

    internal bool IsEmpty => string.IsNullOrWhiteSpace(Text);

    internal bool IsSaved => TryGetValue(out AttemptValue? value) && value == Saved;

    // False when the text is not a weight; an empty field is the value null, which deletes the attempt.
    internal bool TryGetValue(out AttemptValue? value)
    {
        value = null;

        if (IsEmpty)
        {
            return true;
        }

        if (!AttemptChecks.TryRead(Text, out decimal weight))
        {
            return false;
        }

        value = new AttemptValue(weight, Good);
        return true;
    }

    internal void Show(AttemptValue? saved)
    {
        Saved = saved;
        Text = saved is { } value ? DisplayFormat.AttemptWeight(value.Weight) : string.Empty;
        Good = saved?.Good ?? true;
    }
}
