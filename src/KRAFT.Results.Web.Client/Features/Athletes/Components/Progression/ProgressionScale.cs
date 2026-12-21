namespace KRAFT.Results.Web.Client.Features.Athletes.Components.Progression;

public sealed class ProgressionScale
{
    private const int MaxIntervals = 5;

    // Padding of 0.4 steps keeps the lowest and highest points off the plot edges.
    private const decimal EdgePadding = 0.4m;

    private static readonly decimal[] NiceMultipliers = [1m, 2m, 2.5m, 5m];

    private readonly PlotArea _area;
    private readonly int _firstDay;
    private readonly int _lastDay;

    private ProgressionScale(PlotArea area, int firstYear, int lastYear, decimal min, decimal max, decimal step)
    {
        _area = area;
        _firstDay = new DateOnly(firstYear, 1, 1).DayNumber;
        _lastDay = new DateOnly(lastYear + 1, 1, 1).DayNumber;
        Min = min;
        Max = max;
        Step = step;

        List<decimal> ticks = [];
        for (decimal tick = min; tick <= max; tick += step)
        {
            ticks.Add(tick);
        }

        Ticks = ticks;
    }

    public decimal Min { get; }

    public decimal Max { get; }

    public decimal Step { get; }

    public IReadOnlyList<decimal> Ticks { get; }

    public IReadOnlyList<YearTick> YearTicks { get; private set; } = [];

    public static ProgressionScale Create(
        IReadOnlyList<DateOnly> dates,
        IReadOnlyList<decimal> values,
        decimal minimumStep,
        PlotArea area,
        double minimumYearLabelSpacing)
    {
        ArgumentNullException.ThrowIfNull(dates);
        ArgumentNullException.ThrowIfNull(values);

        if (dates.Count == 0 || values.Count == 0)
        {
            throw new ArgumentException("A progression scale needs at least one point.", nameof(values));
        }

        decimal low = values.Min();
        decimal high = values.Max();
        decimal step = NiceStep(high - low, minimumStep);
        decimal min = Math.Floor((low - (step * EdgePadding)) / step) * step;
        decimal max = Math.Ceiling((high + (step * EdgePadding)) / step) * step;

        if (low >= 0 && min < 0)
        {
            min = 0;
        }

        int firstYear = dates.Min().Year;
        int lastYear = dates.Max().Year;
        ProgressionScale scale = new(area, firstYear, lastYear, min, max, step);
        scale.YearTicks = scale.BuildYearTicks(firstYear, lastYear, minimumYearLabelSpacing);
        return scale;
    }

    public double X(DateOnly date) =>
        _area.Left + ((double)(date.DayNumber - _firstDay) / (_lastDay - _firstDay) * (_area.Right - _area.Left));

    public double Y(decimal value) =>
        _area.Bottom - ((double)((value - Min) / (Max - Min)) * (_area.Bottom - _area.Top));

    private static decimal NiceStep(decimal span, decimal minimumStep)
    {
        decimal magnitude = 1m;
        while (magnitude * 10m <= minimumStep)
        {
            magnitude *= 10m;
        }

        while (magnitude > minimumStep)
        {
            magnitude /= 10m;
        }

        while (true)
        {
            foreach (decimal multiplier in NiceMultipliers)
            {
                decimal candidate = multiplier * magnitude;
                if (candidate >= minimumStep && span / candidate <= MaxIntervals)
                {
                    return candidate;
                }
            }

            magnitude *= 10m;
        }
    }

    private List<YearTick> BuildYearTicks(int firstYear, int lastYear, double minimumLabelSpacing)
    {
        int yearCount = lastYear - firstYear + 1;
        double yearWidth = (_area.Right - _area.Left) / yearCount;
        int labelEvery = Math.Max(1, (int)Math.Ceiling(minimumLabelSpacing / yearWidth));

        List<YearTick> ticks = [];
        for (int year = firstYear; year <= lastYear; year++)
        {
            double x = X(new DateOnly(year, 1, 1));
            double next = X(new DateOnly(year + 1, 1, 1));
            ticks.Add(new YearTick(year, x, (x + next) / 2, (year - firstYear) % labelEvery == 0));
        }

        return ticks;
    }
}
