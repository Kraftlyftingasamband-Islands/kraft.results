namespace KRAFT.Results.Contracts.Platforms;

// A group's times in Icelandic time, which is UTC all year (DOMAIN.md § Schedule). A null time is not set yet.
public sealed record class GroupTimes(
    DateTime? StartsAt,
    DateTime? WeighInFrom,
    DateTime? WeighInTo,
    DateTime? EquipmentCheckFrom,
    DateTime? EquipmentCheckTo);
