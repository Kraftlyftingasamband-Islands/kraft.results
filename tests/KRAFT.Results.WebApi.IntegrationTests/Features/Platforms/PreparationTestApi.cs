using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;

using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.Contracts.Users;
using KRAFT.Results.Tests.Shared;
using KRAFT.Results.WebApi.IntegrationTests.Builders;
using KRAFT.Results.WebApi.IntegrationTests.Features.Nominations;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Platforms;

// The requests "Holl og tímar" makes for a meet's sessions and groups.
internal static class PreparationTestApi
{
    internal static async Task SignInAsOperatorAsync(HttpClient client)
    {
        HttpResponseMessage login = await client.PostAsJsonAsync(
            "/users/login",
            new LoginCommand(TestSeedConstants.MeetOperatorUser.Username, TestSeedConstants.MeetOperatorUser.Password),
            CancellationToken.None);
        login.EnsureSuccessStatusCode();
        AuthenticatedResponse? token = await login.Content.ReadFromJsonAsync<AuthenticatedResponse>(CancellationToken.None);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token!.AccessToken);
    }

    internal static async Task<MeetPreparation> ReadAsync(HttpClient client, string meet)
    {
        HttpResponseMessage response = await client.GetAsync($"/meets/{meet}/preparation", CancellationToken.None);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<MeetPreparation>(CancellationToken.None))!;
    }

    internal static async Task<int> AddPlatformAsync(HttpClient client, string meet)
    {
        HttpResponseMessage response = await client.PostAsync($"/meets/{meet}/preparation/platforms", null, CancellationToken.None);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<int>(CancellationToken.None);
    }

    internal static async Task<int> AddGroupAsync(HttpClient client, string meet, int platformId)
    {
        HttpResponseMessage response = await client.PostAsJsonAsync($"/meets/{meet}/preparation/groups", new AddGroupCommand(platformId), CancellationToken.None);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<int>(CancellationToken.None);
    }

    // The ids of new groups on the platform, added one after another: two to each session.
    internal static async Task<List<int>> AddGroupsAsync(HttpClient client, string meet, int platformId, int count)
    {
        List<int> groups = [];

        for (int i = 0; i < count; i++)
        {
            groups.Add(await AddGroupAsync(client, meet, platformId));
        }

        return groups;
    }

    internal static Task<HttpResponseMessage> ChangeGroupAsync(HttpClient client, string meet, int groupId, int platformId, int? sessionId) =>
        client.PutAsJsonAsync($"/meets/{meet}/preparation/groups/{groupId}", new ChangeGroupCommand(platformId, sessionId), CancellationToken.None);

    internal static Task<HttpResponseMessage> ChangeSessionAsync(HttpClient client, string meet, int sessionId, DateOnly day, TimeOnly? weighInFrom) =>
        client.PutAsJsonAsync($"/meets/{meet}/preparation/sessions/{sessionId}", new ChangeSessionCommand(day, weighInFrom), CancellationToken.None);

    // Moves a meet to other days; registration opened a month before its start.
    internal static async Task MoveMeetAsync(HttpClient admin, string meet, DateOnly startDate, DateOnly endDate)
    {
        UpdateMeetCommand command = new UpdateMeetCommandBuilder()
            .WithTitle($"Moved {Guid.NewGuid():N}")
            .WithStartDate(startDate)
            .WithEndDate(endDate)
            .WithRegistrationOpensOn(startDate.AddDays(-30))
            .Build();
        (await admin.PutAsJsonAsync($"/meets/{meet}", command, CancellationToken.None)).EnsureSuccessStatusCode();
    }

    internal static async Task ShouldFailAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        response.StatusCode.ShouldBe(status);
        (await response.Content.ReadAsStringAsync(CancellationToken.None)).ShouldContain(code);
    }

    // Each session as its groups' ids, in the order and with the numbers the API gives.
    internal static List<List<int>> Layout(MeetPreparation preparation)
    {
        preparation.Sessions.Select(s => s.Number).ShouldBe(Enumerable.Range(1, preparation.Sessions.Count));
        List<int> numbers = [.. preparation.Sessions.SelectMany(s => s.Groups).Select(g => g.Number)];
        numbers.ShouldBe(Enumerable.Range(1, numbers.Count));
        return [.. preparation.Sessions.Select(s => s.Groups.Select(g => g.GroupId).ToList())];
    }

    internal static List<PreparationGroup> GroupsOf(MeetPreparation preparation) => [.. preparation.Sessions.SelectMany(s => s.Groups)];

    internal static void ShouldBeLayout(MeetPreparation preparation, params int[][] expected) =>
        Layout(preparation).Select(s => string.Join(',', s)).ShouldBe(expected.Select(s => string.Join(',', s)));
}
