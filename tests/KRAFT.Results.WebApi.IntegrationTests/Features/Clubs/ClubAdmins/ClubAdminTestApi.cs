using System.Globalization;
using System.Net.Http.Json;

using KRAFT.Results.Contracts.Clubs;
using KRAFT.Results.Contracts.Users;
using KRAFT.Results.WebApi.IntegrationTests.Builders;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Clubs.ClubAdmins;

internal static class ClubAdminTestApi
{
    internal static async Task<int> CreateClubAsync(HttpClient client, string countryCode = "ISL", string? title = null)
    {
        CreateClubCommandBuilder builder = new CreateClubCommandBuilder().WithCountryCode(countryCode);

        if (title is not null)
        {
            builder.WithTitle(title);
        }

        HttpResponseMessage response = await client.PostAsJsonAsync("/teams", builder.Build(), CancellationToken.None);
        response.EnsureSuccessStatusCode();

        return int.Parse(response.Headers.Location!.ToString().TrimStart('/'), CultureInfo.InvariantCulture);
    }

    internal static async Task<(int UserId, CreateUserCommand Command)> CreateUserAsync(HttpClient client)
    {
        CreateUserCommand command = new CreateUserCommandBuilder().Build();
        HttpResponseMessage response = await client.PostAsJsonAsync("/users", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        List<UserSummary>? users = await client.GetFromJsonAsync<List<UserSummary>>("/users", CancellationToken.None);
        return (users!.First(u => u.Email == command.Email).UserId, command);
    }

    internal static async Task<int> GetSeededUserIdAsync(HttpClient client)
    {
        List<UserSummary>? users = await client.GetFromJsonAsync<List<UserSummary>>("/users", CancellationToken.None);
        return users!.First(u => u.Email == Constants.TestUser.Email).UserId;
    }

    internal static Task<HttpResponseMessage> ChangeAsync(HttpClient client, int userId, int? clubId, bool confirmed = false) =>
        client.PutAsJsonAsync($"/users/{userId}/club-admin", new ChangeClubAdminCommand(clubId, confirmed), CancellationToken.None);

    internal static async Task AppointAsync(HttpClient client, int userId, int clubId)
    {
        HttpResponseMessage response = await ChangeAsync(client, userId, clubId);
        response.EnsureSuccessStatusCode();
    }

    internal static async Task<int?> GetClubAdminClubIdAsync(HttpClient client, int userId)
    {
        UserEditDetails? details = await client.GetFromJsonAsync<UserEditDetails>($"/users/{userId}/edit", CancellationToken.None);
        return details!.ClubAdminClubId;
    }
}
