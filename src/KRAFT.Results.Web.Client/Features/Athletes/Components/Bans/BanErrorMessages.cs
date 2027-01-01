using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using KRAFT.Results.Contracts;

namespace KRAFT.Results.Web.Client.Features.Athletes.Components.Bans;

internal static class BanErrorMessages
{
    internal const string Generic = "Villa kom upp. Reyndu aftur síðar.";

    internal const string FromAfterTo = "„Frá“ má ekki vera á eftir „Til“.";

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

    internal static string For(HttpStatusCode status, ErrorResponse? error) =>
        error?.Code switch
        {
            ErrorCodes.BansFromDateAfterToDate => FromAfterTo,
            ErrorCodes.BansDateOutOfRange => "Dagsetning þarf að vera á bilinu 01.01.1900 til 31.12.2100.",
            ErrorCodes.BansDuplicate => "Keppnisbann fyrir þetta tímabil er þegar skráð.",
            _ when status == HttpStatusCode.NotFound => "Keppnisbannið fannst ekki.",
            _ => Generic,
        };
}
