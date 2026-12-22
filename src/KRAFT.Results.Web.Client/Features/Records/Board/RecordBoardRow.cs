using KRAFT.Results.Contracts.Records;
using KRAFT.Results.Web.Client.Features.Records.History;

namespace KRAFT.Results.Web.Client.Features.Records.Board;

public sealed record class RecordBoardRow(
    string WeightClass,
    string WeightClassSlug,
    RecordBoardSlot Squat,
    RecordBoardSlot Bench,
    RecordBoardSlot Deadlift,
    RecordBoardSlot Total)
{
    public IReadOnlyList<RecordBoardSlot> Slots => [Squat, Bench, Deadlift, Total];

    /// <summary>
    /// Lays the groups the records API returns out as one row per weight class, in the order the API lists the classes.
    /// </summary>
    public static IReadOnlyList<RecordBoardRow> FromGroups(IReadOnlyList<RecordGroup> groups)
    {
        ArgumentNullException.ThrowIfNull(groups);

        Dictionary<string, IReadOnlyList<RecordEntry>> byLift = groups.ToDictionary(g => g.Lift, g => g.Records);

        IEnumerable<(string Title, string Slug)> weightClasses = groups
            .SelectMany(g => g.Records)
            .Select(r => (r.WeightCategory, r.WeightCategorySlug))
            .Distinct();

        return weightClasses
            .Select(wc => new RecordBoardRow(
                wc.Title,
                wc.Slug,
                RecordBoardSlot.Create(RecordLift.Squat, Find(RecordLift.Squat, wc.Slug), null),
                RecordBoardSlot.Create(RecordLift.Bench, Find(RecordLift.Bench, wc.Slug), Find(RecordLift.BenchSingle, wc.Slug)),
                RecordBoardSlot.Create(RecordLift.Deadlift, Find(RecordLift.Deadlift, wc.Slug), Find(RecordLift.DeadliftSingle, wc.Slug)),
                RecordBoardSlot.Create(RecordLift.Total, Find(RecordLift.Total, wc.Slug), null)))
            .ToList();

        RecordEntry? Find(RecordLift lift, string weightClassSlug) =>
            byLift.TryGetValue(lift.Slug, out IReadOnlyList<RecordEntry>? records)
                ? records.FirstOrDefault(r => r.WeightCategorySlug == weightClassSlug)
                : null;
    }

    public RecordBoardSlot Slot(RecordLift lift)
    {
        ArgumentNullException.ThrowIfNull(lift);

        return lift.BaseSlug switch
        {
            "squat" => Squat,
            "bench" => Bench,
            "deadlift" => Deadlift,
            _ => Total,
        };
    }
}
