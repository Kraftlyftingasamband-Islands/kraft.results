namespace KRAFT.Results.Contracts.Records;

/// <param name="EquipmentType">Null for classic.</param>
/// <param name="Era">The slug of the era, or null for the current era.</param>
/// <param name="Entries">The standards to set or remove. Slots not listed stay as they are.</param>
public sealed record class SaveRecordStandardsCommand(
    string Gender,
    string AgeCategory,
    string? EquipmentType,
    string? Era,
    IReadOnlyList<RecordStandardEntry> Entries);
