namespace KRAFT.Results.Web.Client.Features.Displays;

// The discs of one side of the bar for a weight, largest first from the inside: the weight less 25 kg for bar and
// collars, halved, split greedily down to 0.25 kg, the smallest disc for record weights
// (docs/ipf-technical-rules-2026.md § 2.3). What cannot be made with these is not drawn; the number shown is what
// counts. Colours: 25 red, 20 blue, 15 yellow; lighter discs may be any colour.
public static class DiscPlan
{
    public const decimal BarWithCollars = 25m;

    // The sleeves either side of the discs and the gap between all pieces, in the drawing's units, as
    // AudienceDisplayPage.razor.css draws them (.aud-sleeve--inner, .aud-sleeve and .aud-bar's gap).
    private const double InnerSleeveWidth = 0.8;
    private const double OuterSleeveWidth = 1.9;
    private const double Gap = 0.18;

    private static readonly Disc[] Discs =
    [
        new(25m, "#d62828", 15, 1.15),
        new(20m, "#1d5fbf", 15, 1.15),
        new(15m, "#f2c430", 13, 1.15),
        new(10m, "#3b3b44", 11, 0.7),
        new(5m, "#f4f4f5", 8, 0.7),
        new(2.5m, "#3b3b44", 6.4, 0.7),
        new(1.25m, "#a9adb8", 5, 0.7),
        new(1m, "#a9adb8", 4.4, 0.5),
        new(0.5m, "#a9adb8", 3.8, 0.5),
        new(0.25m, "#a9adb8", 3.2, 0.5),
    ];

    public static IReadOnlyList<Disc> ForSide(decimal weight)
    {
        List<Disc> side = [];
        decimal left = (weight - BarWithCollars) / 2;

        foreach (Disc disc in Discs)
        {
            while (left >= disc.Weight)
            {
                side.Add(disc);
                left -= disc.Weight;
            }
        }

        return side;
    }

    // The width of the drawn side, so the page can shrink a heavy bar to fit its column.
    public static double Width(IReadOnlyList<Disc> side)
    {
        ArgumentNullException.ThrowIfNull(side);

        return InnerSleeveWidth + side.Sum(disc => disc.Width) + OuterSleeveWidth + (Gap * (side.Count + 1));
    }
}
