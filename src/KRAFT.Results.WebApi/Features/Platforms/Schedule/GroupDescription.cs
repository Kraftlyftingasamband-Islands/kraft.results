using KRAFT.Results.Contracts.Meets;

namespace KRAFT.Results.WebApi.Features.Platforms.Schedule;

// A short description of a group's classes for the meet page (DOMAIN.md § Schedule), women first, as in
// "Allar konur og karlar 66–74 kg" or "Unglingaflokkur karla 105 kg".
internal static class GroupDescription
{
    private const string Women = "Konur";
    private const string Men = "Karlar";
    private const string OpenAgeCategory = "open";

    internal static string For(IReadOnlyCollection<MeetRegisteredLifter> group, IReadOnlyCollection<MeetRegisteredLifter> meet)
    {
        List<string> parts = [];

        foreach (string gender in new[] { Women, Men })
        {
            List<MeetRegisteredLifter> inGroup = [.. group.Where(l => l.Gender == gender)];

            if (inGroup.Count == 0)
            {
                continue;
            }

            List<MeetRegisteredLifter> inMeet = [.. meet.Where(l => l.Gender == gender)];
            parts.Add(inGroup.Count == inMeet.Count ? Everyone(gender) : $"{Who(gender, inGroup)} {Weights(inGroup, inMeet)}");
        }

        return string.Join(" og ", parts.Select((part, i) => i == 0 ? part : LowerFirst(part)));
    }

    private static string Everyone(string gender) => gender == Women ? "Allar konur" : "Allir karlar";

    private static string Who(string gender, List<MeetRegisteredLifter> lifters)
    {
        List<MeetRegisteredLifter> byAgeCategory = [.. lifters.DistinctBy(l => l.AgeCategorySlug)];

        if (byAgeCategory is not [{ AgeCategorySlug: { Length: > 0 } slug, AgeCategory: { Length: > 0 } label }] || slug == OpenAgeCategory)
        {
            return gender;
        }

        string ofGender = gender == Women ? "kvenna" : "karla";
        return $"{label} {ofGender}";
    }

    private static string Weights(List<MeetRegisteredLifter> group, List<MeetRegisteredLifter> meet)
    {
        List<string> meetClasses = [.. Classes(meet)];
        List<string> groupClasses = [.. Classes(group)];

        if (groupClasses.Count == 1)
        {
            return $"{groupClasses[0]} kg";
        }

        int first = meetClasses.IndexOf(groupClasses[0]);
        int last = meetClasses.IndexOf(groupClasses[^1]);

        if (last - first + 1 == groupClasses.Count)
        {
            return $"{groupClasses[0]}–{groupClasses[^1]} kg";
        }

        return $"{string.Join(", ", groupClasses[..^1])} og {groupClasses[^1]} kg";
    }

    private static IEnumerable<string> Classes(IEnumerable<MeetRegisteredLifter> lifters) =>
        lifters
            .GroupBy(l => l.WeightCategory)
            .OrderBy(c => c.Max(l => l.WeightCategoryMaxWeight))
            .Select(c => c.Key);

    private static string LowerFirst(string text) =>
        string.Concat(text[..1].ToLower(System.Globalization.CultureInfo.GetCultureInfo("is-IS")), text[1..]);
}
