using KRAFT.Results.Contracts.Records;

namespace KRAFT.Results.Web.Client.Features.Records.History;

/// <summary>
/// An unbroken run of records by one holder: one lifter, or the standard without a lifter.
/// </summary>
/// <param name="Entries">The run's records, oldest first.</param>
public sealed record class RecordHolderRun(string? Athlete, string? AthleteSlug, IReadOnlyList<RecordHistoryEntry> Entries)
{
    public const string StandardName = "Íslenski staðallinn";

    public string HolderName => Athlete ?? StandardName;

    public RecordHistoryEntry First => Entries[0];

    public RecordHistoryEntry Last => Entries[^1];

    /// <summary>
    /// Splits entries, oldest first, into runs, oldest first. A holder who regains a record starts a new run.
    /// </summary>
    public static IReadOnlyList<RecordHolderRun> Split(IReadOnlyList<RecordHistoryEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);

        List<RecordHolderRun> runs = [];
        List<RecordHistoryEntry> current = [];

        foreach (RecordHistoryEntry entry in entries)
        {
            if (current.Count > 0 && HolderKey(current[0]) != HolderKey(entry))
            {
                runs.Add(Create(current));
                current = [];
            }

            current.Add(entry);
        }

        if (current.Count > 0)
        {
            runs.Add(Create(current));
        }

        return runs;
    }

    private static string? HolderKey(RecordHistoryEntry entry) => entry.AthleteSlug ?? entry.Athlete;

    private static RecordHolderRun Create(List<RecordHistoryEntry> entries) =>
        new(entries[0].Athlete, entries[0].AthleteSlug, entries);
}
