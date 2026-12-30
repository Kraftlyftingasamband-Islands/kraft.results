using KRAFT.Results.Contracts;
using KRAFT.Results.WebApi.Abstractions;

namespace KRAFT.Results.WebApi.Features.Platforms;

internal static class PreparationErrors
{
    internal static readonly Error InternationalMeet = new(
        ErrorCodes.PreparationInternationalMeet,
        "An international meet is not prepared here.");

    internal static readonly Error RegistrationOpen = new(
        ErrorCodes.PreparationRegistrationOpen,
        "Lot numbers are drawn and groups proposed once registration has closed.");

    internal static readonly Error LotsLocked = new(
        ErrorCodes.PreparationLotsLocked,
        "Lot numbers cannot be drawn again once a lifter has been weighed in or an attempt recorded.");

    internal static readonly Error LotNumberTaken = new(
        ErrorCodes.PreparationLotNumberTaken,
        "Another lifter in the meet has this lot number.");

    internal static readonly Error LotNumberMustBePositive = new(
        ErrorCodes.PreparationLotNumberMustBePositive,
        "A lot number must be 1 or higher.");

    internal static readonly Error LifterNotFound = new(
        ErrorCodes.PreparationLifterNotFound,
        "The lifter is not registered for the meet.");

    internal static readonly Error GroupNotFound = new(
        ErrorCodes.PreparationGroupNotFound,
        "The group was not found in the meet.");

    internal static readonly Error PlatformNotFound = new(
        ErrorCodes.PreparationPlatformNotFound,
        "The platform was not found in the meet.");

    internal static readonly Error GroupNotEmpty = new(
        ErrorCodes.PreparationGroupNotEmpty,
        "Only an empty group can be removed.");

    internal static readonly Error PlatformNotEmpty = new(
        ErrorCodes.PreparationPlatformNotEmpty,
        "Only a platform without groups can be removed.");

    internal static readonly Error SessionNotFound = new(
        ErrorCodes.PreparationSessionNotFound,
        "The session was not found in the meet.");

    internal static readonly Error SessionFull = new(
        ErrorCodes.PreparationSessionFull,
        "The session already has three groups on the platform.");

    internal static readonly Error DayOutsideMeet = new(
        ErrorCodes.PreparationDayOutsideMeet,
        "A session must be on one of the meet's days.");

    internal static readonly Error SessionsOutOfOrder = new(
        ErrorCodes.PreparationSessionsOutOfOrder,
        "A session's weigh-in must start after that of the session before it and before that of the session after it.");

    internal static readonly Error ScheduleRegistrationOpen = new(
        ErrorCodes.PreparationRegistrationOpen,
        "The schedule is published once registration has closed.");

    internal static readonly Error SessionWithoutWeighIn = new(
        ErrorCodes.PreparationSessionWithoutWeighIn,
        "Every session with lifters needs a weigh-in start before the schedule is published.");

    internal static readonly Error ScheduleNotPublished = new(
        ErrorCodes.ScheduleNotPublished,
        "The meet's schedule has not been published.");

    internal static readonly Error Changed = new(
        ErrorCodes.PreparationChanged,
        "Someone else changed the meet's preparation at the same time. Try again.");
}
