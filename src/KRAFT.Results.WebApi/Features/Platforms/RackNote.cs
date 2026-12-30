using KRAFT.Results.WebApi.Abstractions;

namespace KRAFT.Results.WebApi.Features.Platforms;

// Anything unusual about a lifter's setup in one lift, for the loaders. A blank note is no note, so callers pass none.
internal readonly record struct RackNote
{
    internal const int MaxLength = 100;

    private RackNote(string value) => Value = value;

    internal string Value { get; }

    internal static Result<RackNote> Create(string value)
    {
        string trimmed = value.Trim();

        return trimmed.Length > MaxLength ? WeighInErrors.NoteTooLong : new RackNote(trimmed);
    }

    internal static RackNote FromStored(string value) => new(value);
}
