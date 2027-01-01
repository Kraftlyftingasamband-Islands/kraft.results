using System.Globalization;
using System.Net.Http.Json;

using KRAFT.Results.Contracts.Clubs;
using KRAFT.Results.Tests.Shared;
using KRAFT.Results.Web.E2ETests.Features.Platforms;

namespace KRAFT.Results.Web.E2ETests;

internal static class TestClubs
{
    private static int _lastNumber;

    // A club's short name is three characters and unique, so random ones clash. No club of the seed data has digits.
    internal static async Task<int> CreateAsync(HttpClient api, string name)
    {
        string shortName = Interlocked.Increment(ref _lastNumber).ToString("D3", CultureInfo.InvariantCulture);
        string title = $"{name} {shortName}";

        HttpResponseMessage response = await api.PostAsJsonAsync("/teams", new CreateClubCommand(title, shortName, title, TestSeedConstants.Country.Code));
        await MeetHeldToday.EnsureAsync(response);

        return int.Parse(response.Headers.Location!.ToString().TrimStart('/'), CultureInfo.InvariantCulture);
    }
}
