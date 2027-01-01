using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Platforms;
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

    // The weigh-in was changed elsewhere while the form was open. It is as just read, or null when it could not be read.
    internal static WeighInProblem Changed(WeighInLifter? savedNow, IReadOnlyList<Discipline> contested)
    {
        const string Refused = "Vigtuninni var breytt á meðan formið var opið og ekkert var vistað.";

        return NoField(savedNow switch
        {
            null => Refused,
            { BodyWeight: decimal bodyWeight } => $"{Refused} Skráð núna: {DisplayFormat.BodyWeight(bodyWeight)} kg, opnar á {Openers(savedNow, contested)}.",
            _ => $"{Refused} Engin vigtun er skráð núna.",
        });
    }

    // "197,5 / 120,0 / –", with a missing opener as a dash.
    internal static string Openers(WeighInLifter lifter, IReadOnlyList<Discipline> contested) =>
        string.Join(" / ", contested.Select(d => lifter.Openers.FirstOrDefault(o => o.Discipline == d) is Opener opener ? DisplayFormat.Weight(opener.Weight) : "–"));

    private static WeighInProblem AtBodyWeight(string message) => new(message, WeighInField.BodyWeight);

    private static WeighInProblem NoField(string message) => new(message, null);
}
