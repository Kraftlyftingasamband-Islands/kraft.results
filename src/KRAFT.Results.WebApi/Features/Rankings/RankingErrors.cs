using KRAFT.Results.WebApi.Abstractions;

namespace KRAFT.Results.WebApi.Features.Rankings;

internal static class RankingErrors
{
    internal const string InvalidYearCode = "Rankings.InvalidYear";
    internal const string MapNeedsEquipmentCode = "Rankings.MapNeedsEquipment";

    // Each equipment type has its own points formula, and the map's lines need a single one.
    internal static readonly Error MapNeedsEquipment = new(
        MapNeedsEquipmentCode,
        "The map needs equipmentType 'classic' or 'equipped'.");

    internal static Error InvalidYear(string value) => new(
        InvalidYearCode,
        $"Year '{value}' is not valid. Use '{RankingYear.AllYearsValue}' for all years or a year such as 2024.");
}
