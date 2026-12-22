using System.Net;
using System.Net.Http.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.WebApi.Features.Participations;
using KRAFT.Results.WebApi.IntegrationTests.Builders;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.ValueObjects;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Meets;

// Íslandsmeistaramót í kraftlyftingum 2013, men 105 kg class, with totals taken from the 2013 men's 74 kg reference.
[Collection(nameof(CalcPlacesToggleTestsCollection))]
public sealed class OpenClassRankingTests(CollectionFixture fixture) : IAsyncLifetime
{
    private const int Normal = 1;
    private const int OpenAndAgeClasses = 2;

    private static readonly DateOnly MeetDate = new(2013, 4, 20);

    private readonly HttpClient _authorizedHttpClient = fixture.CreateAuthorizedHttpClient();
    private readonly string _suffix = UniqueShortCode.Next();
    private readonly List<string> _athleteSlugs = [];
    private readonly List<string> _meetSlugs = [];
    private readonly List<(int MeetId, int ParticipationId)> _participations = [];

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public async ValueTask DisposeAsync()
    {
        foreach ((int meetId, int participationId) in Enumerable.Reverse(_participations))
        {
            await _authorizedHttpClient.DeleteAsync($"/meets/{meetId}/participants/{participationId}", CancellationToken.None);
        }

        foreach (string slug in _meetSlugs)
        {
            await _authorizedHttpClient.DeleteAsync($"/meets/{slug}", CancellationToken.None);
        }

        foreach (string slug in _athleteSlugs)
        {
            await _authorizedHttpClient.DeleteAsync($"/athletes/{slug}", CancellationToken.None);
        }

        _authorizedHttpClient.Dispose();
    }

    [Fact]
    public async Task RanksAllAgeCategoriesTogether_InCombinedMeet()
    {
        (int meetId, _) = await CreateMeetAsync(OpenAndAgeClasses);
        (int masters2, int junior, int masters3, int open) = await AddFourLiftersAsync(meetId);

        await AssertRankedAcrossCategoriesAsync(masters2, junior, masters3, open);
    }

    [Fact]
    public async Task RanksEachAgeCategoryAlone_InNormalMeet()
    {
        (int meetId, _) = await CreateMeetAsync(Normal);
        (int masters2, int junior, int masters3, int open) = await AddFourLiftersAsync(meetId);

        (int Place, int? TeamPoints)[] stored = await ReadRankingsAsync(masters2, junior, masters3, open);

        stored.ShouldAllBe(r => r.Place == 1);
        stored.ShouldAllBe(r => r.TeamPoints == 12);
    }

    [Fact]
    public async Task RanksAcrossCategories_WhenModeChangesToCombined()
    {
        (int meetId, string slug) = await CreateMeetAsync(Normal);
        (int masters2, int junior, int masters3, int open) = await AddFourLiftersAsync(meetId);

        await UpdateModeAsync(slug, OpenAndAgeClasses);

        await AssertRankedAcrossCategoriesAsync(masters2, junior, masters3, open);
    }

    [Fact]
    public async Task RanksEachCategoryAlone_WhenModeChangesBackToNormal()
    {
        (int meetId, string slug) = await CreateMeetAsync(OpenAndAgeClasses);
        (int masters2, int junior, int masters3, int open) = await AddFourLiftersAsync(meetId);

        await UpdateModeAsync(slug, Normal);

        (int Place, int? TeamPoints)[] stored = await ReadRankingsAsync(masters2, junior, masters3, open);

        stored.ShouldAllBe(r => r.Place == 1);
    }

    [Fact]
    public async Task RanksEveryoneAgain_WhenLifterIsRemovedFromCombinedMeet()
    {
        (int meetId, _) = await CreateMeetAsync(OpenAndAgeClasses);
        (int masters2, int junior, int masters3, int open) = await AddFourLiftersAsync(meetId);

        HttpResponseMessage response = await _authorizedHttpClient.DeleteAsync(
            $"/meets/{meetId}/participants/{masters2}",
            CancellationToken.None);
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        _participations.Remove((meetId, masters2));

        (int Place, int? TeamPoints)[] stored = await ReadRankingsAsync(junior, masters3, open);

        stored.Select(r => r.Place).ShouldBe([1, 2, 3]);
        stored.Select(r => r.TeamPoints).ShouldBe([12, 9, 8]);
    }

    private async Task AssertRankedAcrossCategoriesAsync(int masters2, int junior, int masters3, int open)
    {
        (int Place, int? TeamPoints)[] stored = await ReadRankingsAsync(masters2, junior, masters3, open);

        stored.Select(r => r.Place).ShouldBe([1, 2, 3, 4]);
        stored.Select(r => r.TeamPoints).ShouldBe([12, 9, 8, 7]);
    }

    private async Task<(int Place, int? TeamPoints)[]> ReadRankingsAsync(params int[] participationIds)
    {
        await using AsyncServiceScope scope = fixture.Factory!.Services.CreateAsyncScope();
        ResultsDbContext dbContext = scope.ServiceProvider.GetRequiredService<ResultsDbContext>();

        List<Participation> rows = await dbContext.Set<Participation>()
            .AsNoTracking()
            .Where(p => participationIds.Contains(p.ParticipationId))
            .ToListAsync(CancellationToken.None);

        return participationIds
            .Select(id => rows.Single(p => p.ParticipationId == id))
            .Select(p => (p.Place, p.TeamPoints))
            .ToArray();
    }

    private async Task UpdateModeAsync(string slug, int resultModeId)
    {
        UpdateMeetCommand command = new UpdateMeetCommandBuilder()
            .WithStartDate(MeetDate)
            .WithResultModeId(resultModeId)
            .Build();

        HttpResponseMessage response = await _authorizedHttpClient.PutAsJsonAsync(
            $"/meets/{slug}", command, CancellationToken.None);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    private async Task<(int MeetId, string Slug)> CreateMeetAsync(int resultModeId)
    {
        CreateMeetCommand command = new CreateMeetCommandBuilder()
            .WithStartDate(MeetDate)
            .WithResultModeId(resultModeId)
            .WithCalcPlaces(true)
            .WithShowTeamPoints(true)
            .Build();

        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(
            "/meets", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        string slug = response.Headers.Location!.ToString().TrimStart('/');
        _meetSlugs.Add(slug);

        MeetDetails? details = await _authorizedHttpClient.GetFromJsonAsync<MeetDetails>(
            $"/meets/{slug}", CancellationToken.None);

        return (details!.MeetId, slug);
    }

    private async Task<(int Masters2, int Junior, int Masters3, int Open)> AddFourLiftersAsync(int meetId)
    {
        int masters2 = await AddLifterAsync(meetId, "Ari", 55, "masters2", 103.0m, (200.0m, 125.0m, 200.0m));
        int junior = await AddLifterAsync(meetId, "Bo", 20, "junior", 102.0m, (190.0m, 127.5m, 200.0m));
        int masters3 = await AddLifterAsync(meetId, "Cai", 65, "masters3", 101.0m, (170.0m, 115.0m, 180.0m));
        int open = await AddLifterAsync(meetId, "Dag", 35, "open", 104.0m, (160.0m, 105.0m, 180.0m));

        return (masters2, junior, masters3, open);
    }

    private async Task<int> AddLifterAsync(
        int meetId,
        string firstName,
        int ageOnMeetDate,
        string ageCategorySlug,
        decimal bodyWeight,
        (decimal Squat, decimal Bench, decimal Deadlift) lifts)
    {
        string lastName = $"Ranked{_suffix}";
        CreateAthleteCommand athleteCommand = new CreateAthleteCommandBuilder()
            .WithFirstName(firstName)
            .WithLastName(lastName)
            .WithDateOfBirth(MeetDate.AddYears(-ageOnMeetDate))
            .Build();

        HttpResponseMessage athleteResponse = await _authorizedHttpClient.PostAsJsonAsync(
            "/athletes", athleteCommand, CancellationToken.None);
        athleteResponse.EnsureSuccessStatusCode();

        string athleteSlug = Slug.Create($"{firstName} {lastName}");
        _athleteSlugs.Add(athleteSlug);

        AddParticipantCommand participantCommand = new AddParticipantCommandBuilder()
            .WithAthleteSlug(athleteSlug)
            .WithBodyWeight(bodyWeight)
            .WithAgeCategorySlug(ageCategorySlug)
            .Build();

        HttpResponseMessage participantResponse = await _authorizedHttpClient.PostAsJsonAsync(
            $"/meets/{meetId}/participants", participantCommand, CancellationToken.None);
        participantResponse.EnsureSuccessStatusCode();

        AddParticipantResponse? added = await participantResponse.Content
            .ReadFromJsonAsync<AddParticipantResponse>(CancellationToken.None);
        int participationId = added!.ParticipationId;
        _participations.Add((meetId, participationId));

        await RecordAttemptAsync(meetId, participationId, Discipline.Squat, lifts.Squat);
        await RecordAttemptAsync(meetId, participationId, Discipline.Bench, lifts.Bench);
        await RecordAttemptAsync(meetId, participationId, Discipline.Deadlift, lifts.Deadlift);

        return participationId;
    }

    private async Task RecordAttemptAsync(int meetId, int participationId, Discipline discipline, decimal weight)
    {
        RecordAttemptCommand command = new RecordAttemptCommandBuilder()
            .WithWeight(weight)
            .WithGood(true)
            .Build();

        HttpResponseMessage response = await _authorizedHttpClient.PutAsJsonAsync(
            $"/meets/{meetId}/participants/{participationId}/attempts/{(int)discipline}/1",
            command,
            CancellationToken.None);

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }
}
