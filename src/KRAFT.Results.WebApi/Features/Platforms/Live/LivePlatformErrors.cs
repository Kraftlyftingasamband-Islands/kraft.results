using KRAFT.Results.Contracts;
using KRAFT.Results.WebApi.Abstractions;

namespace KRAFT.Results.WebApi.Features.Platforms.Live;

internal static class LivePlatformErrors
{
    internal static readonly Error MeetNotOngoing = new(
        ErrorCodes.PlatformsMeetNotOngoing,
        "A platform is run only on the days the meet is ongoing.");

    internal static readonly Error NotCurrent = new(
        ErrorCodes.PlatformsNotCurrent,
        "The lifter, lift or round is not the current one on the platform.");

    internal static readonly Error BarNotReady = new(
        ErrorCodes.PlatformsBarNotReady,
        "The bar has not been made ready for this lift, or the lift has already started.");

    internal static readonly Error RoundAlreadyMarked = new(
        ErrorCodes.PlatformsRoundAlreadyMarked,
        "The round is already marked for this lifter.");

    internal static readonly Error Changed = new(
        ErrorCodes.PlatformsChanged,
        "The platform changed at the same time. Nothing was saved.");

    internal static readonly Error WeightMustBePositive = new(
        ErrorCodes.PlatformsWeightMustBePositive,
        "A weight must be a number above zero.");

    internal static readonly Error LiftNotContested = new(
        ErrorCodes.PlatformsLiftNotContested,
        "The meet does not contest this lift.");

    internal static readonly Error RoundUnknown = new(
        ErrorCodes.PlatformsRoundUnknown,
        "A round is 1, 2 or 3.");

    internal static readonly Error NothingToUndo = new(
        ErrorCodes.PlatformsNothingToUndo,
        "Nothing done on the platform today is left to undo.");

    internal static readonly Error UndoNotNewest = new(
        ErrorCodes.PlatformsUndoNotNewest,
        "The action is no longer the newest one on the platform. Nothing was undone.");

    internal static readonly Error AttemptNotMarked = new(
        ErrorCodes.PlatformsAttemptNotMarked,
        "The lifter has no judged attempt in this round.");

    internal static readonly Error ExtraAttemptNotAllowed = new(
        ErrorCodes.PlatformsExtraAttemptNotAllowed,
        "An extra attempt is given only in the current group's current lift, for the current round or the round just finished.");

    internal static readonly Error SkipNotAllowed = new(
        ErrorCodes.PlatformsSkipNotAllowed,
        "Only a lifter due in the current round can skip it.");

    internal static readonly Error AlreadyWithdrawn = new(
        ErrorCodes.PlatformsAlreadyWithdrawn,
        "The lifter has already withdrawn.");

    internal static readonly Error NotWithdrawn = new(
        ErrorCodes.PlatformsNotWithdrawn,
        "The lifter has not withdrawn.");

    // The description is the operator screen's Icelandic sentence for each rule broken.
    internal static Error WeightBreaksRule(string messages) => new(ErrorCodes.PlatformsWeightBreaksRule, messages);
}
