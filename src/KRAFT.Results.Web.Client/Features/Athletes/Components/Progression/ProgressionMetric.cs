namespace KRAFT.Results.Web.Client.Features.Athletes.Components.Progression;

public sealed class ProgressionMetric
{
    private readonly Func<ProgressionPoint, decimal?> _select;
    private readonly bool _isPoints;

    private ProgressionMetric(string key, string label, bool isPoints, Func<ProgressionPoint, decimal?> select)
    {
        Key = key;
        Label = label;
        _isPoints = isPoints;
        _select = select;
    }

    public static ProgressionMetric Total { get; } = new("total", "Samtala", isPoints: false, p => p.Total);

    public static ProgressionMetric Squat { get; } = new("squat", "Hnébeygja", isPoints: false, p => p.Squat);

    public static ProgressionMetric Bench { get; } = new("bench", "Bekkpressa", isPoints: false, p => p.Bench);

    public static ProgressionMetric Deadlift { get; } = new("deadlift", "Réttstöðulyfta", isPoints: false, p => p.Deadlift);

    public static ProgressionMetric Points { get; } = new("points", "IPF GL", isPoints: true, p => p.Points);

    public static IReadOnlyList<ProgressionMetric> All { get; } = [Total, Squat, Bench, Deadlift, Points];

    public string Key { get; }

    public string Label { get; }

    // Kilogram steps stay on whole plates; points use whole-point steps.
    public decimal MinimumStep => _isPoints ? 1m : 5m;

    // A missing lift or missing IPF GL is stored as zero or null; neither is a result to plot.
    public decimal? ValueOf(ProgressionPoint point)
    {
        ArgumentNullException.ThrowIfNull(point);
        return _select(point) is decimal value && value > 0 ? value : null;
    }

    public string Format(decimal value) =>
        _isPoints ? $"{DisplayFormat.Points(value)} stig" : $"{DisplayFormat.Weight(value)} kg";
}
