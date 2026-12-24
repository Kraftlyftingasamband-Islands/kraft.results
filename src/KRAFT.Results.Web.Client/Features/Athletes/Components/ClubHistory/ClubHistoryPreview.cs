using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;

namespace KRAFT.Results.Web.Client.Features.Athletes.Components.ClubHistory;

// The server counts the results a history change gives another club; the dialogs say so before saving.
internal sealed record ClubHistoryPreview(int? ChangedResultCount, HttpStatusCode? Status, ErrorResponse? Error)
{
    internal const string NoResultsChange = "Engin úrslit breytast.";

    internal bool Failed => Status is not null;

    internal static async Task<ClubHistoryPreview> FetchAsync(HttpClient httpClient, string url)
    {
        try
        {
            HttpResponseMessage response = await httpClient.GetAsync(new Uri(url, UriKind.Relative));

            if (response.IsSuccessStatusCode)
            {
                ClubHistoryChangePreview? preview = await response.Content.ReadFromJsonAsync<ClubHistoryChangePreview>();
                return new ClubHistoryPreview(preview?.ChangedResultCount, null, null);
            }

            return new ClubHistoryPreview(null, response.StatusCode, await ClubHistoryErrorMessages.ReadErrorAsync(response));
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException)
        {
            // Saving still goes through the API's rules; without a count the dialog shows no line.
            return new ClubHistoryPreview(null, null, null);
        }
    }

    internal static string ChangedClub(int count) =>
        count == 0 ? NoResultsChange : $"{count} úrslit fá annað félag.";

    internal static string NewClubFromDate(int count, string club) =>
        count == 0 ? NoResultsChange : $"{count} úrslit frá þessum degi fá félagið {club}.";
}
