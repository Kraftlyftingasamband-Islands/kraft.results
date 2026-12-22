namespace KRAFT.Results.Contracts.Records;

/// <param name="Era">The era slug, or null for the current era.</param>
/// <param name="Today">The server's date, which the standing duration of the current record counts to.</param>
/// <param name="Current">The record the board shows for the slot, or null when the slot has no record.</param>
/// <param name="Entries">Every record in the slot, oldest first.</param>
public sealed record class RecordHistoryResponse(
    string Gender,
    string AgeCategory,
    string EquipmentType,
    string? Era,
    RecordWeightClass WeightClass,
    string Lift,
    DateOnly Today,
    RecordWeightClass? PreviousWeightClass,
    RecordWeightClass? NextWeightClass,
    RecordHistoryEntry? Current,
    IReadOnlyList<RecordHistoryEntry> Entries);
