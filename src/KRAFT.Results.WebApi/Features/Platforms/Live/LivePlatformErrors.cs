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
}
