namespace KRAFT.Results.Web.Client.Features.Meets.Components.Entry;

// One field of a lifter: what is typed in it and why its last save failed.
internal abstract class SaveSlot
{
    internal string Text { get; set; } = string.Empty;

    internal SaveFailure? Failure { get; set; }

    // A failure only matters while the field still holds a value the server has not confirmed.
    internal SaveFailure? UnsavedFailure => IsSaved ? null : Failure;

    internal bool IsEmpty => string.IsNullOrWhiteSpace(Text);

    internal abstract bool IsSaved { get; }
}
