using System.Net;
using System.Net.Http.Json;

using KRAFT.Results.Contracts;

namespace KRAFT.Results.Web.Client.Features.Platforms;

internal static class PreparationMessages
{
    internal const string SaveFailed = "Ekki tókst að vista. Reyndu aftur.";

    // Shown on "Holl og tímar" and in "Dagskrá" on the meet page: the check has no time of its own (DOMAIN.md § Schedule).
    internal const string EquipmentCheck = "Búnaðarskoðun fyrir eða á meðan á vigtun stendur";

    // Publishing the schedule answers with its own messages; RegistrationOpen means something else there.
    internal const string GroupWithoutTimeCode = ErrorCodes.PreparationGroupWithoutTime;

    internal static string ForPublishCode(string? code) => code switch
    {
        ErrorCodes.PreparationRegistrationOpen => "Dagskráin er birt þegar skráningu lýkur.",
        GroupWithoutTimeCode => "Öll holl með keppendum þurfa tíma áður en dagskráin er birt.",
        _ => ForCode(code),
    };

    // What /prepare and /weigh-in show when their data cannot be read; each page gives its own fallback.
    internal static string ForLoad(HttpStatusCode status, string? code, string fallback) => (status, code) switch
    {
        (HttpStatusCode.NotFound, _) => "Mótið fannst ekki.",
        (HttpStatusCode.Forbidden, _) => "Þú hefur ekki aðgang að undirbúningi þessa móts.",
        (HttpStatusCode.Conflict, ErrorCodes.PreparationInternationalMeet) => ForCode(code),
        _ => fallback,
    };

    internal static async Task<string?> ReadCodeAsync(HttpResponseMessage response)
    {
        try
        {
            ErrorResponse? error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
            return error?.Code;
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or NotSupportedException)
        {
            return null;
        }
    }

    internal static string ForCode(string? code) => code switch
    {
        ErrorCodes.PreparationRegistrationOpen => "Skráning er enn opin.",
        ErrorCodes.PreparationLotsLocked => "Ekki er hægt að draga aftur eftir að keppandi hefur verið vigtaður eða lyfta skráð.",
        ErrorCodes.PreparationLotNumberTaken => "Annar keppandi á mótinu hefur þetta rásnúmer.",
        ErrorCodes.PreparationLotNumberMustBePositive => "Rásnúmer verður að vera 1 eða hærra.",
        ErrorCodes.PreparationGroupNotEmpty => "Aðeins er hægt að fjarlægja tómt holl.",
        ErrorCodes.PreparationPlatformNotEmpty => "Aðeins er hægt að fjarlægja pall án holla.",
        ErrorCodes.PreparationInternationalMeet => "Alþjóðleg mót eru ekki undirbúin hér.",
        ErrorCodes.PreparationChanged => "Einhver annar breytti undirbúningnum á sama tíma. Reyndu aftur.",
        _ => SaveFailed,
    };
}
