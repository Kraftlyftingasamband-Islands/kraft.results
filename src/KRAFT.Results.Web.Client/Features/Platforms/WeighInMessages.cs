using KRAFT.Results.Contracts;
using KRAFT.Results.Web.Client.Features.Meets.Components.Entry;

namespace KRAFT.Results.Web.Client.Features.Platforms;

internal static class WeighInMessages
{
    // A body weight outside the registered class reads as it does on the results page. The server does not say which
    // lift an opener refusal is about, so those name no field.
    internal static WeighInProblem ForCode(string? code, decimal bodyWeight, string? registeredClass) => code switch
    {
        ErrorCodes.MeetsOutsideRegisteredWeightClass => AtBodyWeight(EntryText.AddParticipantError(code, bodyWeight, registeredClass)),
        "Meets.NoMatchingWeightCategory" => AtBodyWeight(EntryText.NoMatchingWeightCategory),
        "Meets.AthleteAlreadyRegistered" => NoField("Keppandinn var vigtaður í öðrum glugga. Opnaðu vigtunina aftur."),
        ErrorCodes.WeighInOpenerMustBePositive => NoField(WeighInForm.InvalidWeight),
        ErrorCodes.WeighInOpenersLocked => NoField("Keppni hófst á meðan formið var opið. Skráðar opnanir héldust óbreyttar og ekkert var vistað."),
        ErrorCodes.WeighInLiftNotContested => NoField("Mótið keppir ekki í þessari grein."),
        { } known when known.StartsWith("BodyWeight.", StringComparison.Ordinal) => AtBodyWeight(EntryText.InvalidBodyWeight),
        _ => NoField(PreparationMessages.ForCode(code)),
    };

    private static WeighInProblem AtBodyWeight(string message) => new(message, WeighInField.BodyWeight);

    private static WeighInProblem NoField(string message) => new(message, null);
}
