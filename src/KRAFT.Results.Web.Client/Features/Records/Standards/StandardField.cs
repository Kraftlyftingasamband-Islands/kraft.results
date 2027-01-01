using KRAFT.Results.Contracts.Records;
using KRAFT.Results.Web.Client.Features.Records.History;

namespace KRAFT.Results.Web.Client.Features.Records.Standards;

/// <summary>
/// The standard of one weight class and lift, as stored and as typed.
/// </summary>
internal sealed class StandardField
{
    private const decimal Step = 0.5m;
    private const decimal MaximumWeight = 1500m;

    private readonly string _weightClass;
    private readonly decimal? _storedWeight;
    private readonly string _storedText;

    public StandardField(RecordStandard standard, RecordLift lift)
    {
        _weightClass = standard.WeightCategorySlug;
        _storedWeight = standard.Weight;
        _storedText = standard.Weight is decimal weight ? DisplayFormat.Weight(weight) : string.Empty;
        Lift = lift;
        Lifter = standard.Athlete;
        Text = _storedText;
    }

    public RecordLift Lift { get; }

    /// <summary>
    /// The lifter the standard credits, which makes it read-only; null when it credits none.
    /// </summary>
    public string? Lifter { get; }

    public string Slot => $"{_weightClass}-{Lift.Slug}";

    public string Id => $"standard-{Slot}";

    public string Text { get; private set; }

    public bool IsInvalid { get; private set; }

    // Untouched text is compared first, because a stored weight with more decimals than shown would not read back.
    public bool IsChanged => Text != _storedText && !(TryRead(out decimal? weight) && weight == _storedWeight);

    public void Type(string text)
    {
        Text = text;
        IsInvalid = false;
    }

    public void Validate() => IsInvalid = IsChanged && !(TryRead(out decimal? weight) && IsAllowed(weight));

    public RecordStandardEntry ToEntry() => TryRead(out decimal? weight)
        ? new RecordStandardEntry(_weightClass, Lift.Slug, weight)
        : throw new InvalidOperationException($"'{Text}' is not a weight.");

    private static bool IsAllowed(decimal? weight) =>
        weight is not decimal value || (value > 0 && value <= MaximumWeight && value % Step == 0);

    // No text is no standard.
    private bool TryRead(out decimal? weight)
    {
        weight = null;

        if (string.IsNullOrWhiteSpace(Text))
        {
            return true;
        }

        if (!DisplayFormat.TryParseWeight(Text, out decimal value))
        {
            return false;
        }

        weight = value;
        return true;
    }
}
