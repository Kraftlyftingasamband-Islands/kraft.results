using KRAFT.Results.Contracts;

namespace KRAFT.Results.WebApi.Enums;

internal static class RecordCategoryExtensions
{
    public static string ToDisplayName(this RecordCategory category) => category switch
    {
        RecordCategory.Squat => Constants.Squat,
        RecordCategory.Bench => Constants.Bench,
        RecordCategory.Deadlift => Constants.Deadlift,
        RecordCategory.Total => Constants.Total,
        RecordCategory.BenchSingle => $"{Constants.Bench} ({Constants.SingeLift})",
        RecordCategory.DeadliftSingle => $"{Constants.Deadlift} ({Constants.SingeLift})",
        _ => string.Empty,
    };

    public static string ToLiftSlug(this RecordCategory category) => category switch
    {
        RecordCategory.Squat => "squat",
        RecordCategory.Bench => "bench",
        RecordCategory.Deadlift => "deadlift",
        RecordCategory.Total => "total",
        RecordCategory.BenchSingle => "bench-single",
        RecordCategory.DeadliftSingle => "deadlift-single",
        _ => string.Empty,
    };

    public static bool TryParseLiftSlug(string slug, out RecordCategory category)
    {
        category = slug switch
        {
            "squat" => RecordCategory.Squat,
            "bench" => RecordCategory.Bench,
            "deadlift" => RecordCategory.Deadlift,
            "total" => RecordCategory.Total,
            "bench-single" => RecordCategory.BenchSingle,
            "deadlift-single" => RecordCategory.DeadliftSingle,
            _ => RecordCategory.None,
        };

        return category != RecordCategory.None;
    }

    public static RecordCategory ToBaseLift(this RecordCategory category) => category switch
    {
        RecordCategory.BenchSingle => RecordCategory.Bench,
        RecordCategory.DeadliftSingle => RecordCategory.Deadlift,
        _ => category,
    };
}
