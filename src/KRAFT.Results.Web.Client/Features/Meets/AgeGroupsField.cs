using KRAFT.Results.Contracts.Meets;

namespace KRAFT.Results.Web.Client.Features.Meets;

internal static class AgeGroupsField
{
    internal const string FieldId = "age-groups";

    internal const string ErrorId = "age-groups-error";

    internal const string RequiredMessage = "Veldu að minnsta kosti einn hóp.";

    // One sentence per group in use, singular or plural by DisplayFormat.AthleteCount's rule.
    internal static string InUseMessage(IReadOnlyList<AgeGroupInUse> groups)
    {
        IEnumerable<string> sentences = groups
            .OrderBy(g => g.Group)
            .Select(g => InUseSentence(g.Group, g.AthleteCount));
        string ending = groups.Sum(g => g.AthleteCount) == 1
            ? "Færðu keppandann í annan flokk eða fjarlægðu hann fyrst."
            : "Færðu þá í annan flokk eða fjarlægðu þá fyrst.";

        return string.Join(" ", [.. sentences, ending]);
    }

    // A title that names no group leaves the usual open meet.
    internal static MeetAgeGroups SuggestedFor(string title) =>
        MeetAgeGroupsExtensions.FromTitle(title) is MeetAgeGroups named and not MeetAgeGroups.None
            ? named
            : MeetAgeGroups.Open;

    private static string InUseSentence(MeetAgeGroups group, int athleteCount)
    {
        bool singular = DisplayFormat.IsSingular(athleteCount);
        string verb = singular ? "er skráður" : "eru skráðir";
        string where = group switch
        {
            MeetAgeGroups.Juniors => singular ? "sem unglingur" : "sem unglingar",
            MeetAgeGroups.Masters => singular ? "sem öldungur" : "sem öldungar",
            _ => "í opnum flokki",
        };

        return $"{DisplayFormat.AthleteCount(athleteCount)} {verb} {where}.";
    }
}
