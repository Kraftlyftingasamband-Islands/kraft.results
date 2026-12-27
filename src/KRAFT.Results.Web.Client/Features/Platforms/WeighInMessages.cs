using KRAFT.Results.Contracts;
using KRAFT.Results.Web.Client.Features.Meets.Components.Entry;

namespace KRAFT.Results.Web.Client.Features.Platforms;

internal static class WeighInMessages
{
    // A body weight outside the registered class reads as it does on the results page.
    internal static string ForCode(string? code, decimal bodyWeight, string? registeredClass) => code switch
    {
        ErrorCodes.MeetsOutsideRegisteredWeightClass => EntryText.AddParticipantError(code, bodyWeight, registeredClass),
        "Meets.NoMatchingWeightCategory" => EntryText.NoMatchingWeightCategory,
        "Meets.AthleteAlreadyRegistered" => "Keppandinn var vigtaður í öðrum glugga. Opnaðu vigtunina aftur.",
        ErrorCodes.WeighInOpenerMustBePositive => WeighInForm.InvalidWeight,
        ErrorCodes.WeighInRackSettingOutOfRange => WeighInForm.InvalidSetting,
        ErrorCodes.WeighInNoteTooLong => "Athugasemd má vera í mesta lagi 100 stafir.",
        ErrorCodes.WeighInLiftNotContested => "Mótið keppir ekki í þessari grein.",
        { } known when known.StartsWith("BodyWeight.", StringComparison.Ordinal) => EntryText.InvalidBodyWeight,
        _ => PreparationMessages.ForCode(code),
    };
}
