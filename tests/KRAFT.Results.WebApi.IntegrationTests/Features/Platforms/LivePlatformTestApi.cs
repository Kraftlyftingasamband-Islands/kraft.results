using System.Net.Http.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.WebApi.IntegrationTests.Features.Clubs.ClubAdmins;
using KRAFT.Results.WebApi.IntegrationTests.Features.Nominations;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Platforms;

internal static class LivePlatformTestApi
{
    // Presses "Afturkalla" on platform 1 for the action its state names; with none there, any id does.
    internal static async Task<HttpResponseMessage> UndoAsync(HttpClient client, string meet)
    {
        PlatformState state = (await client.GetFromJsonAsync<PlatformState>($"/meets/{meet}/platforms/1/", CancellationToken.None))!;
        return await UndoAsync(client, meet, state.Undo?.PlatformActionId ?? 0);
    }

    internal static Task<HttpResponseMessage> UndoAsync(HttpClient client, string meet, int platformActionId) =>
        client.PostAsJsonAsync($"/meets/{meet}/platforms/1/undo", new UndoCommand(platformActionId), CancellationToken.None);

    // A meet ongoing today with one platform. Each lifter is weighed in with the given openers, in lift order; with two
    // groups the second lifter lifts in group 2, and lot numbers follow the lifters' order.
    internal static async Task<(string Meet, List<LiveLifter> Lifters)> RunningMeetAsync(HttpClient admin, HttpClient meetOperator, decimal[][] openers, int groups)
    {
        int clubId = await ClubAdminTestApi.CreateClubAsync(admin);
        string meet = await NominationTestApi.CreateMeetAsync(admin);
        List<(string Slug, decimal Limit)> registered = [];

        for (int i = 0; i < openers.Length; i++)
        {
            string slug = await NominationTestApi.CreateLifterAsync(admin, clubId);
            (_, decimal limit) = await NominationTestApi.RegisterInClassAsync(admin, meet, slug);
            registered.Add((slug, limit));
        }

        await NominationTestApi.MoveMeetAsync(admin, meet, startsInDays: 10);
        (await meetOperator.PostAsync($"/meets/{meet}/preparation/lots", null, CancellationToken.None)).EnsureSuccessStatusCode();
        (await meetOperator.PostAsync($"/meets/{meet}/preparation/groups/proposal", null, CancellationToken.None)).EnsureSuccessStatusCode();

        for (int i = 0; i < registered.Count; i++)
        {
            (await meetOperator.PutAsJsonAsync($"/meets/{meet}/preparation/lots/{registered[i].Slug}", new CorrectLotNumberCommand(100 + i), CancellationToken.None)).EnsureSuccessStatusCode();
        }

        if (groups == 2)
        {
            MeetPreparation preparation = (await meetOperator.GetFromJsonAsync<MeetPreparation>($"/meets/{meet}/preparation/", CancellationToken.None))!;
            HttpResponseMessage added = await meetOperator.PostAsJsonAsync($"/meets/{meet}/preparation/groups", new AddGroupCommand(preparation.Platforms[0].PlatformId), CancellationToken.None);
            added.EnsureSuccessStatusCode();
            int groupId = await added.Content.ReadFromJsonAsync<int>(CancellationToken.None);
            (await meetOperator.PutAsJsonAsync($"/meets/{meet}/preparation/lifters/group", new MoveLiftersCommand([registered[1].Slug], groupId), CancellationToken.None)).EnsureSuccessStatusCode();
        }

        await NominationTestApi.MoveMeetAsync(admin, meet, startsInDays: 0);

        Discipline[] lifts = [Discipline.Squat, Discipline.Bench, Discipline.Deadlift];
        List<LiveLifter> lifters = [];

        for (int i = 0; i < registered.Count; i++)
        {
            (string slug, decimal limit) = registered[i];
            List<Opener> lifterOpeners = [.. openers[i].Select((weight, lift) => new Opener(lifts[lift], weight))];
            (await meetOperator.PutAsJsonAsync($"/meets/{meet}/preparation/weigh-in/{slug}", new WeighInCommand(limit - 1m, lifterOpeners, Confirmed: true), CancellationToken.None)).EnsureSuccessStatusCode();
        }

        MeetWeighIn weighIn = (await meetOperator.GetFromJsonAsync<MeetWeighIn>($"/meets/{meet}/preparation/weigh-in", CancellationToken.None))!;
        Dictionary<string, int> participations = weighIn.Groups.SelectMany(g => g.Lifters).ToDictionary(l => l.AthleteSlug, l => l.ParticipationId!.Value);

        foreach ((string slug, _) in registered)
        {
            lifters.Add(new LiveLifter(slug, participations[slug]));
        }

        return (meet, lifters);
    }
}
