using KRAFT.Results.WebApi.Abstractions;

namespace KRAFT.Results.WebApi.Features.Rankings;

internal static class RankingErrors
{
    internal const string InvalidYearCode = "Rankings.InvalidYear";

    internal static Error InvalidYear(string value) => new(
        InvalidYearCode,
        $"Year '{value}' is not valid. Use '{Get.RankingYear.AllYearsValue}' for all years or a year such as 2024.");
}
