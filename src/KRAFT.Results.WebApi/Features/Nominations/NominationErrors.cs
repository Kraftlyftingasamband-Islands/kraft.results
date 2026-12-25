using KRAFT.Results.Contracts;
using KRAFT.Results.WebApi.Abstractions;

namespace KRAFT.Results.WebApi.Features.Nominations;

internal static class NominationErrors
{
    internal static readonly Error NotFound = new(ErrorCodes.NominationsNotFound, "The registration was not found or has been withdrawn.");

    internal static readonly Error AthleteNotInClub = new(ErrorCodes.NominationsAthleteNotInClub, "The lifter's club on the meet date is not the caller's club.");

    internal static readonly Error MembershipTooShort = new(ErrorCodes.NominationsMembershipTooShort, "The lifter has not been in an Icelandic club long enough before the meet.");

    internal static readonly Error AthleteBanned = new(ErrorCodes.NominationsAthleteBanned, "The lifter is banned on the meet date.");

    internal static readonly Error TooYoung = new(ErrorCodes.NominationsTooYoung, "The lifter turns 13 or younger in the meet's year.");

    internal static readonly Error DateOfBirthMissing = new(ErrorCodes.NominationsDateOfBirthMissing, "The lifter has no date of birth.");

    internal static readonly Error AgeGroupNotOffered = new(ErrorCodes.NominationsAgeGroupNotOffered, "The meet is not for the lifter's age groups.");

    internal static readonly Error AlreadyRegistered = new(ErrorCodes.NominationsAlreadyRegistered, "The lifter is already registered for the meet or has a result in it.");

    internal static readonly Error KennitalaMissing = new(ErrorCodes.NominationsKennitalaMissing, "The lifter has no kennitala.");

    internal static readonly Error RegistrationNotOpen = new(ErrorCodes.NominationsRegistrationNotOpen, "Registration for the meet has not opened.");

    internal static readonly Error RegistrationClosed = new(ErrorCodes.NominationsRegistrationClosed, "Registration for the meet has closed.");

    internal static readonly Error MeetTakesNoRegistrations = new(ErrorCodes.NominationsMeetTakesNoRegistrations, "The meet takes no registrations.");

    internal static readonly Error AgeCategoryNotOffered = new(ErrorCodes.NominationsAgeCategoryNotOffered, "The age category is not offered to the lifter at this meet.");

    internal static readonly Error WeightCategoryNotOffered = new(ErrorCodes.NominationsWeightCategoryNotOffered, "The weight class is not offered to the lifter in that age category at this meet.");

    internal static readonly Error WeightClassChangesClosed = new(ErrorCodes.NominationsWeightClassChangesClosed, "Weight classes can no longer be changed for the meet.");

    internal static readonly Error HasParticipation = new(ErrorCodes.NominationsHasParticipation, "The lifter already has a result in the meet.");

    internal static readonly Error MeetStarted = new(ErrorCodes.NominationsMeetStarted, "The meet has started; the registration can no longer be withdrawn.");

    internal static readonly Error RemovalReasonRequired = new(ErrorCodes.NominationsRemovalReasonRequired, $"A removal needs a reason of 1 to {Nomination.RemovalReasonMaxLength} characters.");

    internal static readonly Error NoClub = new(ErrorCodes.NominationsNoClub, "The lifter has no club on the meet's start date.");

    internal static readonly Error RequestNotWaiting = new(ErrorCodes.NominationsRequestNotWaiting, "The request has already been answered or withdrawn.");

    internal static readonly Error DeclineReasonTooLong = new(ErrorCodes.NominationsDeclineReasonTooLong, $"A decline reason is at most {Nomination.DeclineReasonMaxLength} characters.");

    internal static readonly Error RequestChanged = new(ErrorCodes.NominationsRequestChanged, "The lifter has changed the request since it was loaded.");

    internal static readonly Error NoLinkedAthlete = new(ErrorCodes.NominationsNoLinkedAthlete, "The caller has no athlete linked to their user.");
}
