namespace KRAFT.Results.Web.Client.Features.Displays;

// The discs of one side for the loaders: DiscPlan's discs, larger and labelled with their weight. Sizes, sleeves and
// gap are in the drawing's units, as LoadersDisplayPage.razor.css draws them (.ld-sleeve--inner, .ld-sleeve and
// .ld-bar's gap).
public static class LoaderDiscs
{
    private const double InnerSleeveWidth = 2;
    private const double OuterSleeveWidth = 5;
    private const double Gap = 0.5;
    private const string Dark = "#1a1a2e";
    private const string Light = "#ffffff";

    private static readonly Dictionary<decimal, (double Height, double Width)> Sizes = new()
    {
        [25m] = (36, 5),
        [20m] = (36, 5),
        [15m] = (32, 5),
        [10m] = (26, 4.4),
        [5m] = (20, 3.8),
        [2.5m] = (16, 4.2),
        [1.25m] = (12.5, 4.6),
        [1m] = (11, 4.2),
        [0.5m] = (10, 4.2),
        [0.25m] = (9, 4.6),
    };

    // The disc colours light enough to need dark writing: yellow, white and grey.
    private static readonly HashSet<string> LightColors = ["#f2c430", "#f4f4f5", "#a9adb8"];

    public static IReadOnlyList<LoaderDisc> ForSide(decimal weight) =>
        [.. DiscPlan.ForSide(weight).Select(ToLoaderDisc)];

    // The width of the drawn side, so the page can shrink a heavy bar to fit its column.
    public static double Width(IReadOnlyList<LoaderDisc> side)
    {
        ArgumentNullException.ThrowIfNull(side);

        return InnerSleeveWidth + side.Sum(disc => disc.Width) + OuterSleeveWidth + (Gap * (side.Count + 1));
    }

    private static LoaderDisc ToLoaderDisc(Disc disc)
    {
        (double height, double width) = Sizes[disc.Weight];
        return new LoaderDisc(disc.Weight, disc.Color, LightColors.Contains(disc.Color) ? Dark : Light, height, width);
    }
}
