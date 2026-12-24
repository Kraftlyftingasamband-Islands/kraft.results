namespace KRAFT.Results.Contracts.Meets;

// DOMAIN.md § Meet age groups.
public static class MeetAgeGroupsExtensions
{
    private const MeetAgeGroups AllGroups = MeetAgeGroups.Juniors | MeetAgeGroups.Open | MeetAgeGroups.Masters;

    // ForLabel is the form's word, as in "Mótið er aðeins fyrir unglinga".
    private static readonly (MeetAgeGroups Group, string Label, string ForLabel, string[] Slugs)[] Groups =
    [
        (MeetAgeGroups.Juniors, "Unglingar", "unglinga", ["subjunior", "junior"]),
        (MeetAgeGroups.Open, "Opinn flokkur", "opinn flokk", ["open"]),
        (MeetAgeGroups.Masters, "Öldungar", "öldunga", ["masters1", "masters2", "masters3", "masters4"]),
    ];

    public static IReadOnlyList<string> Labels(this MeetAgeGroups groups) =>
        groups.IsLimited()
            ? [.. Groups.Where(g => groups.HasFlag(g.Group)).Select(g => g.Label)]
            : [];

    // "Mótið er aðeins fyrir unglinga og öldunga."
    public static string OnlyForSentence(this MeetAgeGroups groups) =>
        $"Mótið er aðeins fyrir {string.Join(" og ", Groups.Where(g => groups.HasFlag(g.Group)).Select(g => g.ForLabel))}.";

    public static IReadOnlyList<string> AgeCategorySlugs(this MeetAgeGroups groups) =>
        [.. Groups.Where(g => !groups.IsLimited() || groups.HasFlag(g.Group)).SelectMany(g => g.Slugs)];

    // A meet with no group set, or every group, is open to everyone and is not limited.
    private static bool IsLimited(this MeetAgeGroups groups) =>
        groups != MeetAgeGroups.None && (groups & AllGroups) != AllGroups;
}
