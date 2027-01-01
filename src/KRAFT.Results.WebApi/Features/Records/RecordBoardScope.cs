using System.Diagnostics.CodeAnalysis;

using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Enums;
using KRAFT.Results.WebApi.Features.Eras;
using KRAFT.Results.WebApi.Features.EraWeightCategories;
using KRAFT.Results.WebApi.ValueObjects;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Records;

/// <summary>
/// The gender, age category, equipment type and era one records board shows.
/// </summary>
/// <param name="Era">The era, or null when no era is current and none was asked for.</param>
/// <param name="ReferenceDate">The date the board's weight classes are active on: in the current era the earlier of today and the era's end date, otherwise the era's end date.</param>
internal sealed record class RecordBoardScope(
    Gender Gender,
    string AgeCategory,
    bool IsClassic,
    Era? Era,
    bool IsCurrentEra,
    DateOnly ReferenceDate)
{
    /// <summary>
    /// The lifts of a board, in the order it shows them.
    /// </summary>
    internal static readonly IReadOnlyList<RecordCategory> Lifts =
    [
        RecordCategory.Squat,
        RecordCategory.Bench,
        RecordCategory.Deadlift,
        RecordCategory.Total,
        RecordCategory.BenchSingle,
        RecordCategory.DeadliftSingle,
    ];

    private const string DefaultEquipmentType = "classic";

    private static readonly string[] ValidAgeCategories =
    [
        "open", "subjunior", "junior", "masters1", "masters2", "masters3", "masters4",
    ];

    private static readonly string[] ValidEquipmentTypes = ["equipped", DefaultEquipmentType];

    public string EquipmentType => IsClassic ? DefaultEquipmentType : "equipped";

    [SuppressMessage("Globalization", "CA1308:Normalize strings to uppercase", Justification = "Age category slugs are lowercase by convention")]
    internal static async Task<Result<RecordBoardScope>> ResolveAsync(
        string gender,
        string ageCategory,
        string? equipmentType,
        string? era,
        ResultsDbContext dbContext,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        if (!Gender.TryParse(gender, out Gender? parsedGender))
        {
            return RecordErrors.InvalidGender;
        }

        if (!ValidAgeCategories.Contains(ageCategory, StringComparer.OrdinalIgnoreCase))
        {
            return RecordErrors.InvalidAgeCategory;
        }

        string resolvedEquipmentType = equipmentType ?? DefaultEquipmentType;

        if (!ValidEquipmentTypes.Contains(resolvedEquipmentType, StringComparer.OrdinalIgnoreCase))
        {
            return RecordErrors.InvalidEquipmentType;
        }

        bool isClassic = string.Equals(resolvedEquipmentType, DefaultEquipmentType, StringComparison.OrdinalIgnoreCase);
        DateOnly today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        Era? currentEra = await dbContext.FindCurrentEraAsync(today, cancellationToken);

        Era? selectedEra = currentEra;

        if (era is not null)
        {
            selectedEra = await dbContext.Set<Era>()
                .FirstOrDefaultAsync(e => e.Slug == era, cancellationToken);

            if (selectedEra is null)
            {
                return RecordErrors.UnknownEra;
            }
        }

        bool isCurrentEra = selectedEra is not null && selectedEra.EraId == currentEra?.EraId;

        // An era that has ended stays current, and its classes end with it
        DateOnly referenceDate = selectedEra is null || (isCurrentEra && today < selectedEra.EndDate)
            ? today
            : selectedEra.EndDate;

        return new RecordBoardScope(
            parsedGender,
            ageCategory.ToLowerInvariant(),
            isClassic,
            selectedEra,
            isCurrentEra,
            referenceDate);
    }

    /// <summary>
    /// Lists the weight classes the board shows, lightest first. Juniors-only classes belong to the junior and sub-junior boards only.
    /// </summary>
    internal async Task<List<BoardWeightCategory>> ListWeightCategoriesAsync(
        ResultsDbContext dbContext,
        CancellationToken cancellationToken)
    {
        if (Era is null)
        {
            return [];
        }

        int eraId = Era.EraId;

        // The class dates are datetime columns, so whole days are compared
        DateTime dayStart = ReferenceDate.ToDateTime(TimeOnly.MinValue);
        DateTime nextDayStart = dayStart.AddDays(1);
        Gender gender = Gender;
        bool excludeJuniorsOnly = AgeCategory is not "junior" and not "subjunior";

        return await dbContext.Set<EraWeightCategory>()
            .Where(ewc => ewc.EraId == eraId)
            .Where(ewc => ewc.FromDate < nextDayStart)
            .Where(ewc => ewc.ToDate >= dayStart)
            .Where(ewc => ewc.WeightCategory.Gender == gender)
            .Where(ewc => !excludeJuniorsOnly || !ewc.WeightCategory.JuniorsOnly)
            .OrderBy(ewc => ewc.WeightCategory.MinWeight)
            .Select(ewc => new BoardWeightCategory(
                ewc.WeightCategoryId,
                ewc.WeightCategory.Title,
                ewc.WeightCategory.Slug))
            .ToListAsync(cancellationToken);
    }
}
