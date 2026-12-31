using System.Net.Http.Json;
using System.Text.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Meets;

namespace KRAFT.Results.Web.Client.Features.Meets.Components.Entry;

// The words results entry shows for the server's answers when a lifter is weighed in or corrected.
internal static class EntryText
{
    internal const string InvalidBodyWeight = "Ekki gild þyngd";
    internal const string AlreadyAdded = "Keppandi er þegar skráður í þetta mót";
    internal const string NoMatchingWeightCategory = "Enginn þyngdarflokkur passar við þessa líkamsþyngd.";
    internal const string SaveFailed = "Villa kom upp. Reyndu aftur síðar.";
    internal const string DateOfBirthMissing = "Fæðingardag vantar";

    private const string NoMatchingWeightCategoryCode = "Meets.NoMatchingWeightCategory";
    private const string AthleteAlreadyRegisteredCode = "Meets.AthleteAlreadyRegistered";

    // IPF technical rules § 5: a registered lifter weighs in only in the registered class.
    internal static string OutsideRegisteredClass(decimal bodyWeight, string registeredWeightCategory) =>
        $"{DisplayFormat.BodyWeight(bodyWeight)} kg er utan {registeredWeightCategory} kg flokks";

    internal static string AddParticipantError(string? code, decimal bodyWeight, string? registeredWeightCategory) =>
        code switch
        {
            ErrorCodes.MeetsOutsideRegisteredWeightClass when registeredWeightCategory is not null => OutsideRegisteredClass(bodyWeight, registeredWeightCategory),
            ErrorCodes.MeetsOutsideRegisteredWeightClass => $"{DisplayFormat.BodyWeight(bodyWeight)} kg er utan skráðs þyngdarflokks",
            AthleteAlreadyRegisteredCode => AlreadyAdded,
            NoMatchingWeightCategoryCode => NoMatchingWeightCategory,
            _ => SaveFailed,
        };

    // Why a lifter cannot be added at a meet whose age groups give them no category, or null when they can.
    internal static string? AgeGroupRefusal(string? code, MeetAgeGroups ageGroups) =>
        code switch
        {
            ErrorCodes.MeetsDateOfBirthMissing => DateOfBirthMissing,
            ErrorCodes.MeetsAgeGroupNotOffered => ageGroups.OnlyForSentence(),
            _ => null,
        };

    // An error body that is not an ErrorResponse (a proxy page, an empty body) reads as no code.
    internal static async Task<string?> ReadErrorCodeAsync(HttpResponseMessage response) => (await ReadErrorAsync(response))?.Code;

    internal static async Task<ErrorResponse?> ReadErrorAsync(HttpResponseMessage response)
    {
        try
        {
            return await response.Content.ReadFromJsonAsync<ErrorResponse>();
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
