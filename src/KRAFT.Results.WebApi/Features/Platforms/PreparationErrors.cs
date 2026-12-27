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

    internal static readonly Error DayPartUnknown = new(
        ErrorCodes.PreparationDayPartUnknown,
        "The part of the day must be the first or the second.");

    internal static readonly Error TimesReversed = new(
        ErrorCodes.PreparationTimesReversed,
        "A weigh-in or equipment check must end after it starts.");

    internal static readonly Error ScheduleRegistrationOpen = new(
        ErrorCodes.PreparationRegistrationOpen,
        "The schedule is published once registration has closed.");

    internal static readonly Error GroupWithoutTime = new(
        ErrorCodes.PreparationGroupWithoutTime,
        "Every group with lifters needs its start, weigh-in and equipment check times before the schedule is published.");

    internal static readonly Error ScheduleNotPublished = new(
        ErrorCodes.ScheduleNotPublished,
        "The meet's schedule has not been published.");

    internal static readonly Error Changed = new(
        ErrorCodes.PreparationChanged,
        "Someone else changed the meet's preparation at the same time. Try again.");
}
