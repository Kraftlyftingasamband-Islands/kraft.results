using System.Linq.Expressions;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.WebApi.Enums;
using KRAFT.Results.WebApi.Features.Records;

namespace KRAFT.Results.WebApi.Features.Meets;

internal static class MeetAttemptRecords
{
    internal static readonly Expression<Func<Record, AttemptRecordRow>> ToRow = r =>
        new AttemptRecordRow(r.RecordCategoryId, r.AgeCategory.Slug, r.AgeCategory.Title);

    private static readonly string[] SlugOrder =
    [
        "open", "subjunior", "junior", "masters1", "masters2", "masters3", "masters4",
    ];

    internal static MeetAttempt ToMeetAttempt(
        Discipline discipline,
        short round,
        decimal weight,
        bool isGood,
        IEnumerable<AttemptRecordRow> records,
        string? gender)
    {
        List<AttemptRecordRow> recordList = records.ToList();

        return new MeetAttempt(discipline, round, weight, isGood)
        {
            RecordAgeCategories = Labels(
                recordList.Where(r => r.Category is RecordCategory.Squat or RecordCategory.Bench or RecordCategory.Deadlift),
                gender),
            SingleLiftRecordAgeCategories = Labels(
                recordList.Where(r => r.Category is RecordCategory.BenchSingle or RecordCategory.DeadliftSingle),
                gender),
        };
    }

    internal static IReadOnlyList<string> TotalRecordAgeCategories(
        IEnumerable<IEnumerable<AttemptRecordRow>> attemptRecords,
        string? gender) =>
        Labels(attemptRecords.SelectMany(r => r).Where(r => r.Category == RecordCategory.Total), gender);

    private static List<string> Labels(IEnumerable<AttemptRecordRow> records, string? gender) =>
        records
            .Select(r => (r.AgeCategorySlug, Label: DisplayNames.ResolveAgeCategoryLabel(r.AgeCategorySlug, r.AgeCategoryTitle, gender)))
            .DistinctBy(r => r.Label)
            .OrderBy(r => SlugRank(r.AgeCategorySlug))
            .ThenBy(r => r.Label, StringComparer.Ordinal)
            .Select(r => r.Label)
            .ToList();

    private static int SlugRank(string? slug)
    {
        int index = slug is null ? -1 : Array.IndexOf(SlugOrder, slug);
        return index < 0 ? SlugOrder.Length : index;
    }
}
