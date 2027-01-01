using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.AgeCategories;
using KRAFT.Results.WebApi.Features.Participations;

namespace KRAFT.Results.WebApi.Features.Meets;

internal static class MeetErrors
{
    internal const string MeetNotFoundCode = "Meets.NotFound";

    internal const string MeetExistsCode = ErrorCodes.MeetsAlreadyExists;

    internal const string SlugExistsCode = "Meets.SlugExists";

    internal const string MeetHasParticipationsCode = "Meets.HasParticipations";
    internal const string MeetHasNominationsCode = ErrorCodes.MeetsHasNominations;

    internal const string ParticipationNotFoundCode = "Meets.ParticipationNotFound";

    internal const string PlaceIsAutomaticCode = "Meets.PlaceIsAutomatic";

    internal const string AthleteAlreadyRegisteredCode = "Meets.AthleteAlreadyRegistered";

    internal const string AgeCategoryNotFoundCode = "Meets.AgeCategoryNotFound";

    internal const string AgeGroupNotOfferedCode = ErrorCodes.MeetsAgeGroupNotOffered;

    internal const string DateOfBirthMissingCode = ErrorCodes.MeetsDateOfBirthMissing;

    internal const string NoMatchingWeightCategoryCode = "Meets.NoMatchingWeightCategory";

    internal const string OutsideRegisteredWeightClassCode = ErrorCodes.MeetsOutsideRegisteredWeightClass;

    internal static readonly Error EmptyTitle = new(
        "Meets.TitleIsEmpty",
        "Title cannot be empty.");

    internal static readonly Error MeetTypeNotFound = new(
        "Meets.MeetTypeNotFound",
        "Meet type not found in database");

    internal static readonly Error MeetNotFound = new(
        MeetNotFoundCode,
        "Meet not found.");

    internal static readonly Error MeetNotOngoing = new(
        "Meets.NotOngoing",
        "Meet is not ongoing.");

    internal static readonly Error TitleTooLong = new(
        "Meets.TitleTooLong",
        $"Title cannot exceed {Meet.TitleMaxLength} characters.");

    internal static readonly Error SlugExists = new(
        SlugExistsCode,
        "A meet with this slug already exists.");

    internal static readonly Error MeetHasParticipations = new(
        MeetHasParticipationsCode,
        "Cannot delete a meet that has participations.");

    internal static readonly Error MeetHasNominations = new(
        MeetHasNominationsCode,
        "Cannot delete a meet that has active registrations.");

    internal static readonly Error AgeCategoryNotFound = new(
        AgeCategoryNotFoundCode,
        "Age category not found.");

    internal static readonly Error WeightCategoryNotFound = new(
        "Meets.WeightCategoryNotFound",
        "Weight category not found.");

    internal static readonly Error ParticipationNotFound = new(
        ParticipationNotFoundCode,
        "Participation not found.");

    internal static readonly Error PlaceOutOfRange = new(
        "Meets.PlaceOutOfRange",
        $"Place must be between {TypedPlace.Min} and {TypedPlace.Max}.");

    internal static readonly Error PlaceIsAutomatic = new(
        PlaceIsAutomaticCode,
        "The meet calculates places automatically.");

    internal static readonly Error AthleteAlreadyRegistered = new(
        AthleteAlreadyRegisteredCode,
        "Athlete is already registered in this meet.");

    internal static readonly Error NoMatchingWeightCategory = new(
        NoMatchingWeightCategoryCode,
        "No matching weight category found for the given body weight.");

    internal static readonly Error OutsideRegisteredWeightClass = new(
        OutsideRegisteredWeightClassCode,
        "The body weight is outside the weight class the lifter is registered in.");

    internal static readonly Error AgeCategoryNotEligible = new(
        ErrorCodes.MeetsAgeCategoryNotEligible,
        "The athlete is not eligible for this age category at this meet.");

    internal static readonly Error AgeGroupNotOffered = new(
        ErrorCodes.MeetsAgeGroupNotOffered,
        "The meet is not for the athlete's age group.");

    internal static readonly Error DateOfBirthMissing = new(
        ErrorCodes.MeetsDateOfBirthMissing,
        "The athlete has no date of birth, and the meet is not for the open class.");

    internal static readonly Error AgeCategorySlugTooLong = new(
        "Meets.AgeCategorySlugTooLong",
        $"Age category slug cannot exceed {AgeCategory.SlugMaxLength} characters.");

    internal static readonly Error AttemptOutOfOrder = new(
        "Meets.AttemptOutOfOrder",
        "Attempt weight must not decrease from a previous round or increase beyond a later round.");

    internal static readonly Error AttemptChanged = new(
        ErrorCodes.MeetsAttemptChanged,
        "Another request stored the attempt at the same time. Nothing was saved.");

    internal static readonly Error EndDateBeforeStartDate = new(
        ErrorCodes.MeetsEndDateBeforeStartDate,
        "End date cannot be before start date.");

    internal static readonly Error InvalidResultMode = new(
        "Meets.InvalidResultMode",
        "Result mode is invalid.");

    internal static readonly Error LocationTooLong = new(
        "Meets.LocationTooLong",
        $"Location cannot exceed {Meet.LocationMaxLength} characters.");

    internal static readonly Error TextTooLong = new(
        "Meets.TextTooLong",
        $"Text cannot exceed {Meet.TextMaxLength} characters.");

    internal static readonly Error TeamSettingsOnInternationalMeet = new(
        "Meets.TeamSettingsOnInternationalMeet",
        "An international meet cannot be in the team competition or show team points.");

    internal static readonly Error TeamSettingsWithoutCalcPlaces = new(
        "Meets.TeamSettingsWithoutCalcPlaces",
        "A meet without automatic places cannot be in the team competition or show team points.");

    internal static readonly Error RegistrationOnInternationalMeet = new(
        ErrorCodes.MeetsRegistrationOnInternationalMeet,
        "An international meet does not take registrations.");

    internal static readonly Error RegistrationOpensAfterDeadline = new(
        ErrorCodes.MeetsRegistrationOpensAfterDeadline,
        $"Registration must open no later than {RegistrationDeadlines.RegistrationClosesDaysBefore} days before the meet.");

    internal static readonly Error AgeGroupsRequired = new(
        ErrorCodes.MeetsAgeGroupsRequired,
        "A meet must be for at least one age group: juniors, open or masters.");

    internal static readonly Error AgeGroupInUse = new(
        ErrorCodes.MeetsAgeGroupInUse,
        "Lifters are in an age group the meet would no longer be for.");

    internal static readonly Error LiftersChanged = new(
        ErrorCodes.MeetsLiftersChanged,
        "The meet's lifters changed while it was being saved.");

    internal static Error InvalidStartDate(DateOnly startDate) => new(
        "Meets.InvalidStartDate",
        $"Start date '{startDate:yyyy-MM-dd}' is invalid. The year must be 1900 or later.");

    internal static Error MeetExists(string title, DateOnly startDate) => new(
        MeetExistsCode,
        $"A meet with the title '{title}' and start date '{startDate:yyyy-MM-dd}' already exists.");
}
