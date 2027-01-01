using System.Net.Http.Json;

using KRAFT.Results.Contracts.Athletes;

namespace KRAFT.Results.WebApi.IntegrationTests.Builders;

internal static class BanSeeding
{
    internal static async Task<int> AddBanAsync(this HttpClient adminClient, string athleteSlug, DateOnly from, DateOnly to)
    {
        HttpResponseMessage response = await adminClient.PostAsJsonAsync(
            $"/athletes/{athleteSlug}/bans", new AddBanCommand(from, to), CancellationToken.None);
        response.EnsureSuccessStatusCode();

        AddedBan? added = await response.Content.ReadFromJsonAsync<AddedBan>(CancellationToken.None);
        return added!.BanId;
    }

    private sealed record class AddedBan(int BanId);
}
