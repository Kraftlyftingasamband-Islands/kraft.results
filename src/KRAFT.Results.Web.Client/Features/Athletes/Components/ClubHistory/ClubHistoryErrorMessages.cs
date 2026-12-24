using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using KRAFT.Results.Contracts;

namespace KRAFT.Results.Web.Client.Features.Athletes.Components.ClubHistory;

internal static class ClubHistoryErrorMessages
{
    internal const string Generic = "Villa kom upp. Reyndu aftur síðar.";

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
            ErrorCodes.ClubHistoryDuplicateStartDate => "Önnur færsla byrjar sama dag.",
            ErrorCodes.ClubHistorySameClubInARow => "Færslan á undan eða eftir er með sama félag.",
            ErrorCodes.ClubHistoryOnlyEntry => "Ekki er hægt að fjarlægja einu færsluna.",
            ErrorCodes.ClubHistoryAthleteIsClubAdmin => error.Description,
            ErrorCodes.ClubHistoryResultWouldLoseClub => "Úrslit sem hafa félag yrðu án félags. Breyttu dagsetningunni eða fjarlægðu ekki elstu færsluna.",
            _ when status == HttpStatusCode.NotFound => "Færslan fannst ekki.",
            _ => Generic,
        };
}
