using System.Net.Http.Json;

using KRAFT.Results.Contracts.Nominations;

namespace KRAFT.Results.Web.Client.Features.Meets.Registrations;

// The caller's own registrations and requests, and the open meets they may ask for. Null when the caller has no
// linked athlete or the answer could not be read.
internal sealed record class MyRequests(IReadOnlyList<MyRegistration> Registrations, IReadOnlyList<RequestableMeet> Requestable)
{
    internal static async Task<MyRequests?> LoadAsync(HttpClient httpClient)
    {
        try
        {
            Task<HttpResponseMessage> registrationsTask = httpClient.GetAsync(new Uri("/users/me/nominations", UriKind.Relative));
            Task<HttpResponseMessage> requestableTask = httpClient.GetAsync(new Uri("/users/me/nominations/requestable", UriKind.Relative));
            HttpResponseMessage registrationsResponse = await registrationsTask;
            HttpResponseMessage requestableResponse = await requestableTask;

            if (!registrationsResponse.IsSuccessStatusCode)
            {
                return null;
            }

            List<MyRegistration> registrations = await registrationsResponse.Content.ReadFromJsonAsync<List<MyRegistration>>() ?? [];

            // Without the open meets the lifter still sees their registrations.
            List<RequestableMeet> requestable = requestableResponse.IsSuccessStatusCode
                ? await requestableResponse.Content.ReadFromJsonAsync<List<RequestableMeet>>() ?? []
                : [];

            return new MyRequests(registrations, requestable);
        }
        catch (HttpRequestException)
        {
            return null;
        }
    }

    internal static async Task<bool> WithdrawAsync(HttpClient httpClient, string meetSlug, int nominationId)
    {
        try
        {
            HttpResponseMessage response = await httpClient.DeleteAsync(new Uri($"/meets/{meetSlug}/nominations/requests/{nominationId}", UriKind.Relative));
            return response.IsSuccessStatusCode;
        }
        catch (HttpRequestException)
        {
            return false;
        }
    }
}
