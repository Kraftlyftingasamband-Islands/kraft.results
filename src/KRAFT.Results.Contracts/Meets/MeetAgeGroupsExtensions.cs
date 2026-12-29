namespace KRAFT.Results.Contracts.Meets;

// DOMAIN.md § Meet age groups.
public static class MeetAgeGroupsExtensions
{
    private const MeetAgeGroups AllGroups = MeetAgeGroups.Juniors | MeetAgeGroups.Open | MeetAgeGroups.Masters;

    // ForLabel is the form's word, as in "Mótið er aðeins fyrir unglinga".
    // Words are matched anywhere in a title; WholeWords only with no letter or digit on either side.
    private static readonly (MeetAgeGroups Group, string Label, string ForLabel, string[] Slugs, string[] Words, string[] WholeWords)[] Groups =
    [
        (MeetAgeGroups.Juniors, "Unglingar", "unglinga", ["subjunior", "junior"], ["ungling", "ungmenn", "dreng", "stúlkn", "junior", "ungdom", "youth"], ["jr"]),
        (MeetAgeGroups.Open, "Opinn flokkur", "opinn flokk", ["open"], ["opnum flokki", "opinn flokk"], ["open"]),
        (MeetAgeGroups.Masters, "Öldungar", "öldunga", ["masters1", "masters2", "masters3", "masters4"], ["öldung", "master"], []),
    ];

    // Open alone is the usual meet and all three is everyone, so neither marks anything worth a label.
    public static IReadOnlyList<string> Labels(this MeetAgeGroups groups) =>
        groups == MeetAgeGroups.Open || (groups & AllGroups) == AllGroups
            ? []
            : [.. Groups.Where(g => groups.HasFlag(g.Group)).Select(g => g.Label)];

    // "Mótið er aðeins fyrir unglinga og öldunga."
    public static string OnlyForSentence(this MeetAgeGroups groups) =>
        $"Mótið er aðeins fyrir {string.Join(" og ", Groups.Where(g => groups.HasFlag(g.Group)).Select(g => g.ForLabel))}.";

    // None is kept as covering everyone so rows stored before every meet had a group still read.
    public static IReadOnlyList<string> AgeCategorySlugs(this MeetAgeGroups groups) =>
        [.. Groups.Where(g => groups == MeetAgeGroups.None || groups.HasFlag(g.Group)).SelectMany(g => g.Slugs)];

    // Each group set in the value, in the order juniors, open, masters.
    public static IReadOnlyList<MeetAgeGroups> Each(this MeetAgeGroups groups) =>
        [.. Groups.Where(g => groups.HasFlag(g.Group)).Select(g => g.Group)];

    public static bool IsValid(this MeetAgeGroups groups) =>
        groups != MeetAgeGroups.None && (groups & ~AllGroups) == 0;

    // The migration AgeGroupsRequired copies this rule into SQL; keep the two in step.
    public static MeetAgeGroups FromTitle(string? title)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            return MeetAgeGroups.None;
        }

        MeetAgeGroups named = MeetAgeGroups.None;

        foreach ((MeetAgeGroups group, _, _, _, string[] words, string[] wholeWords) in Groups)
        {
            if (words.Any(w => title.Contains(w, StringComparison.OrdinalIgnoreCase))
                || wholeWords.Any(w => ContainsWholeWord(title, w)))
            {
                named |= group;
            }
        }

        return named;
    }

    private static bool ContainsWholeWord(string title, string word)
    {
        int start = 0;

        while ((start = title.IndexOf(word, start, StringComparison.OrdinalIgnoreCase)) >= 0)
        {
            int end = start + word.Length;
            bool boundedBefore = start == 0 || !char.IsLetterOrDigit(title[start - 1]);
            bool boundedAfter = end == title.Length || !char.IsLetterOrDigit(title[end]);

            if (boundedBefore && boundedAfter)
            {
                return true;
            }

            start++;
        }

        return false;
    }
}
