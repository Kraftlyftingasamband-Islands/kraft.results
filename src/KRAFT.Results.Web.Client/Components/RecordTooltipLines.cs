using KRAFT.Results.Contracts.Meets;

namespace KRAFT.Results.Web.Client.Components;

internal static class RecordTooltipLines
{
    private const string RecordPrefix = "Met: ";
    private const string SingleLiftRecordPrefix = "Met í stakri grein: ";

    public static IReadOnlyList<string> ForAttempt(MeetAttempt attempt)
    {
        List<string> lines = [];

        if (attempt.RecordAgeCategories.Count != 0)
        {
            lines.Add(RecordPrefix + string.Join(", ", attempt.RecordAgeCategories));
        }

        if (attempt.SingleLiftRecordAgeCategories.Count != 0)
        {
            lines.Add(SingleLiftRecordPrefix + string.Join(", ", attempt.SingleLiftRecordAgeCategories));
        }

        return lines;
    }

    public static IReadOnlyList<string> ForTotal(MeetParticipation participation) =>
        [RecordPrefix + string.Join(", ", participation.TotalRecordAgeCategories)];
}
