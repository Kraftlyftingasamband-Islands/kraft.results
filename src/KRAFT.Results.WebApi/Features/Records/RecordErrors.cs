using KRAFT.Results.Contracts;
using KRAFT.Results.WebApi.Abstractions;

namespace KRAFT.Results.WebApi.Features.Records;

internal static class RecordErrors
{
    internal const string UnknownWeightCategoryCode = "Records.UnknownWeightCategory";
    internal const string UnknownLiftCode = "Records.UnknownLift";

    internal static readonly Error InvalidGender = new("Records.InvalidGender", "Invalid gender parameter.");

    internal static readonly Error InvalidAgeCategory = new("Records.InvalidAgeCategory", "Invalid age category.");

    internal static readonly Error InvalidEquipmentType = new("Records.InvalidEquipmentType", "Invalid equipment type.");

    internal static readonly Error UnknownEra = new("Records.UnknownEra", "Unknown era.");

    internal static readonly Error UnknownWeightCategory = new(UnknownWeightCategoryCode, "Unknown weight category.");

    internal static readonly Error UnknownLift = new(UnknownLiftCode, "Unknown lift.");

    internal static readonly Error StandardHasLifter = new(
        ErrorCodes.RecordsStandardHasLifter,
        "A standard that credits a lifter cannot be changed.");

    internal static readonly Error InvalidStandardWeight = new(
        ErrorCodes.RecordsInvalidStandardWeight,
        "A standard must be above 0 kg, at most 1500 kg and a multiple of 0.5 kg.");

    internal static readonly Error InvalidStandardSlot = new(
        ErrorCodes.RecordsInvalidStandardSlot,
        "Each entry must name a weight class and a lift on the board, and each slot only once.");
}
