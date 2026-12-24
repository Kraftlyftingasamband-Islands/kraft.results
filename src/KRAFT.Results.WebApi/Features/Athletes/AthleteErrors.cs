using KRAFT.Results.Contracts;
using KRAFT.Results.WebApi.Abstractions;

namespace KRAFT.Results.WebApi.Features.Athletes;

internal static class AthleteErrors
{
    internal const string AlreadyExistsCode = "Athletes.AlreadyExists";
    internal const string AthleteNotFoundCode = "Athletes.NotFound";
    internal const string AthleteHasParticipationsCode = "Athletes.HasParticipations";
    internal const string AthleteHasActiveClaimCode = ErrorCodes.AthletesHasActiveClaim;
    internal const string AthleteHasNominationsCode = ErrorCodes.AthletesHasNominations;

    internal static readonly Error AlreadyExists = new(
        AlreadyExistsCode,
        "An athlete with that name and date of birth already exists.");

    // The descriptions below are shown as is in the registration page's dialog, so they are in Icelandic.
    internal static readonly Error AlreadyRegistered = new(
        AlreadyExistsCode,
        "Þessi keppandi er þegar skráður. Hafðu samband við KRAFT.");

    internal static readonly Error KennitalaInClub = new(
        ErrorCodes.AthletesKennitalaInClub,
        "Þessi keppandi er þegar í félaginu.");

    internal static readonly Error KennitalaInOtherClub = new(
        ErrorCodes.AthletesKennitalaInOtherClub,
        "Þessi keppandi er skráður í annað félag. Hafðu samband við KRAFT til að skrá félagaskipti.");

    internal static Error FirstNameIsEmpty => new(
        "Athletes.FirstNameIsEmpty",
        "First name cannot be empty.");

    internal static Error LastNameIsEmpty => new(
        "Athletes.LastNameIsEmpty",
        "Last name cannot be empty.");

    internal static Error InvalidGender => new(
        "Athletes.InvalidGender",
        "Gender must be 'm' or 'f'.");

    internal static Error DateOfBirthInFuture => new(
        "Athletes.DateOfBirthInFuture",
        "Fæðingardagur má ekki vera í framtíðinni.");

    internal static Error ClubRequired => new(
        "Athletes.ClubRequired",
        "A club is required.");

    internal static Error AthleteNotFound => new(
        AthleteNotFoundCode,
        "Athlete not found.");

    internal static Error AthleteHasActiveClaim => new(
        AthleteHasActiveClaimCode,
        "Cannot delete an athlete that has a waiting or approved claim.");

    internal static Error AthleteHasParticipations => new(
        AthleteHasParticipationsCode,
        "Cannot delete an athlete that has participations.");

    internal static Error AthleteHasNominations => new(
        AthleteHasNominationsCode,
        "Cannot delete an athlete that has active registrations.");
}
