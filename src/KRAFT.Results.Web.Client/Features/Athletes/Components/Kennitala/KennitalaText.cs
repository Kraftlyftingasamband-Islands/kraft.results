using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using KRAFT.Results.Contracts;

namespace KRAFT.Results.Web.Client.Features.Athletes.Components.Kennitala;

// The texts shown when saving a kennitala is refused, wherever it is saved (DOMAIN.md § Kennitala).
internal static class KennitalaText
{
    internal const string Taken = "Þessi kennitala er þegar skráð. Hafðu samband við KRAFT.";
    internal const string Mismatch = "Kennitalan passar ekki við fæðingardaginn. Hafðu samband við KRAFT.";
    internal const string Invalid = "Þetta er ekki gild kennitala. Hún er tíu tölustafir og byrjar á fæðingardeginum.";
    internal const string OnlyKraftChanges = "Aðeins KRAFT getur breytt skráðri kennitölu.";
    internal const string Forbidden = "Keppandinn er nú í öðru félagi. Aðeins KRAFT, keppandinn sjálfur og núverandi félag geta skráð kennitöluna.";
    internal const string Error = "Villa kom upp. Reyndu aftur síðar.";

    internal static async Task<string> ErrorMessageForAsync(HttpResponseMessage response)
    {
        try
        {
            return response.StatusCode switch
            {
                HttpStatusCode.Conflict => Taken,
                HttpStatusCode.Forbidden => ForbiddenMessage(await response.Content.ReadFromJsonAsync<ProblemTitle>()),
                HttpStatusCode.BadRequest => BadRequestMessage(await response.Content.ReadFromJsonAsync<ErrorResponse>()),
                _ => Error,
            };
        }
        catch (JsonException)
        {
            return Error;
        }
    }

    // A 403 is a problem response whose title is the error code.
    private static string ForbiddenMessage(ProblemTitle? problem) =>
        problem?.Title switch
        {
            ErrorCodes.KennitalaForbidden => Forbidden,
            ErrorCodes.KennitalaOnlyGlobalAdminChanges => OnlyKraftChanges,
            _ => Error,
        };

    private static string BadRequestMessage(ErrorResponse? error) =>
        error?.Code switch
        {
            ErrorCodes.KennitalaDateOfBirthMismatch => Mismatch,
            ErrorCodes.KennitalaInvalid => Invalid,
            _ => Error,
        };

    private sealed record class ProblemTitle(string? Title);
}
