using KRAFT.Results.Contracts;
using KRAFT.Results.WebApi.Abstractions;

namespace KRAFT.Results.WebApi.Features.Platforms;

internal static class WeighInErrors
{
    internal static readonly Error LiftNotContested = new(
        ErrorCodes.WeighInLiftNotContested,
        "The meet does not contest this lift, so it takes no opener or rack setting for it.");

    internal static readonly Error OpenerMustBePositive = new(
        ErrorCodes.WeighInOpenerMustBePositive,
        "An opener must be a weight above zero.");

    internal static readonly Error DuplicateOpener = new(
        ErrorCodes.WeighInDuplicateOpener,
        "A lift takes one opener.");

    internal static readonly Error OpenersLocked = new(
        ErrorCodes.WeighInOpenersLocked,
        "Lifting has started, so a saved opener is changed on the platform's operator screen.");

    internal static readonly Error Changed = new(
        ErrorCodes.WeighInChanged,
        "The lifter's weigh-in has changed since the form read it.");

    internal static readonly Error RackSettingOutOfRange = new(
        ErrorCodes.WeighInRackSettingOutOfRange,
        $"A rack height, safety height or block height is a whole number from {RackSettingNumber.Min} to {RackSettingNumber.Max}.");

    internal static readonly Error RackPositionUnknown = new(
        ErrorCodes.WeighInRackPositionUnknown,
        "The squat rack position must be in, out, left in or right in.");

    internal static readonly Error RackSettingUnknown = new(
        ErrorCodes.WeighInRackSettingUnknown,
        "The request names a rack setting that does not exist.");

    internal static readonly Error NoteTooLong = new(
        ErrorCodes.WeighInNoteTooLong,
        $"A rack note holds at most {RackNote.MaxLength} characters.");

    internal static Error OpenersQuestionable(string warnings) => new(ErrorCodes.WeighInOpenersQuestionable, warnings);
}
