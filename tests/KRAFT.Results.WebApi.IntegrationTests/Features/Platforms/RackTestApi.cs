using System.Net.Http.Json;

using KRAFT.Results.Contracts.Platforms;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Platforms;

// The requests the "Statíf" page makes.
internal static class RackTestApi
{
    internal static IReadOnlyList<RackSetting> All { get; } = Enum.GetValues<RackSetting>();

    internal static string Url(string meet) => $"/meets/{meet}/preparation/racks";

    internal static async Task<MeetRacks> ReadAsync(HttpClient client, string meet)
    {
        HttpResponseMessage response = await client.GetAsync(Url(meet), CancellationToken.None);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<MeetRacks>(CancellationToken.None))!;
    }

    internal static async Task<RackLifter> ReadLifterAsync(HttpClient client, string meet, string athleteSlug)
    {
        MeetRacks racks = await ReadAsync(client, meet);
        return racks.Groups.SelectMany(g => g.Lifters).Concat(racks.Unplaced).Single(l => l.AthleteSlug == athleteSlug);
    }

    internal static Task<HttpResponseMessage> ChangeAsync(HttpClient client, string meet, string athleteSlug, RackSetting setting, RackSettings settings) =>
        client.PutAsJsonAsync($"{Url(meet)}/{athleteSlug}", new ChangeRackSettingCommand(setting, settings), CancellationToken.None);

    // Changes every setting, one request each.
    internal static async Task ChangeAllAsync(HttpClient client, string meet, string athleteSlug, RackSettings settings)
    {
        foreach (RackSetting setting in All)
        {
            (await ChangeAsync(client, meet, athleteSlug, setting, settings)).EnsureSuccessStatusCode();
        }
    }
}
