namespace KRAFT.Results.Contracts.Platforms;

// Every time of one group; a time that differs from the stored one is saved. A changed start of the first group of a
// platform's part of the day moves the part's other times and suggests the empty ones (DOMAIN.md § Schedule).
public sealed record class ChangeGroupTimesCommand(
    DateTime? StartsAt,
    DateTime? WeighInFrom,
    DateTime? WeighInTo,
    DateTime? EquipmentCheckFrom,
    DateTime? EquipmentCheckTo);
