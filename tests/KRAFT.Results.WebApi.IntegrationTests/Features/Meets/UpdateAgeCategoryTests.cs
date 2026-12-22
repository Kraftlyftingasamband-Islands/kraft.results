using System.Net;
using System.Net.Http.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.WebApi.IntegrationTests.Builders;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.ValueObjects;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Meets;

[Collection(nameof(MeetsCollection))]
public sealed class UpdateAgeCategoryTests(CollectionFixture fixture) : IAsyncLifetime
{
    private readonly HttpClient _authorizedHttpClient = fixture.CreateAuthorizedHttpClient();
    private readonly List<string> _athleteSlugs = [];
    private readonly List<(int MeetId, string MeetSlug)> _meets = [];
    private readonly List<(int MeetId, int ParticipationId)> _participations = [];

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public async ValueTask DisposeAsync()
    {
        foreach ((int meetId, int participationId) in Enumerable.Reverse(_participations))
        {
            await _authorizedHttpClient.DeleteAsync($"/meets/{meetId}/participants/{participationId}", CancellationToken.None);
        }

        foreach ((int _, string meetSlug) in Enumerable.Reverse(_meets))
        {
            await _authorizedHttpClient.DeleteAsync($"/meets/{meetSlug}", CancellationToken.None);
        }

        foreach (string slug in _athleteSlugs)
        {
            await _authorizedHttpClient.DeleteAsync($"/athletes/{slug}", CancellationToken.None);
        }

        _authorizedHttpClient.Dispose();
    }

    [Fact]
    public async Task MovesNextLifterUp_WhenLifterLeavesGroup()
    {
        // Arrange
        (int meetId, string meetSlug) = await CreateMeetAsync(calcPlaces: true);
        int first = await AddLifterAsync(meetId, "open", squat: 200m, bench: 130m, deadlift: 250m);
        int second = await AddLifterAsync(meetId, "open", squat: 180m, bench: 110m, deadlift: 210m);

        // Act
        await UpdateAgeCategoryAsync(meetId, first, "junior");

        // Assert
        IReadOnlyList<MeetParticipation> participations = await GetParticipationsAsync(meetSlug);
        RankOf(participations, second).ShouldBe(1);
        RankOf(participations, first).ShouldBe(1);
    }

    [Fact]
    public async Task RanksMovedLifterByTotal_InNewGroup()
    {
        // Arrange
        (int meetId, string meetSlug) = await CreateMeetAsync(calcPlaces: true);
        int mover = await AddLifterAsync(meetId, "open", squat: 180m, bench: 110m, deadlift: 210m);
        int strongerJunior = await AddLifterAsync(meetId, "junior", squat: 200m, bench: 130m, deadlift: 250m);
        int weakerJunior = await AddLifterAsync(meetId, "junior", squat: 100m, bench: 60m, deadlift: 120m);

        // Act
        await UpdateAgeCategoryAsync(meetId, mover, "junior");

        // Assert
        IReadOnlyList<MeetParticipation> participations = await GetParticipationsAsync(meetSlug);
        RankOf(participations, strongerJunior).ShouldBe(1);
        RankOf(participations, mover).ShouldBe(2);
        RankOf(participations, weakerJunior).ShouldBe(3);
    }

    [Fact]
    public async Task ChangesNoPlace_WhenAgeCategoryIsUnchanged()
    {
        // Arrange
        (int meetId, string meetSlug) = await CreateMeetAsync(calcPlaces: true);
        int first = await AddLifterAsync(meetId, "open", squat: 200m, bench: 130m, deadlift: 250m);
        int second = await AddLifterAsync(meetId, "open", squat: 180m, bench: 110m, deadlift: 210m);

        // Act
        await UpdateAgeCategoryAsync(meetId, first, "open");

        // Assert
        IReadOnlyList<MeetParticipation> participations = await GetParticipationsAsync(meetSlug);
        RankOf(participations, first).ShouldBe(1);
        RankOf(participations, second).ShouldBe(2);
    }

    [Fact]
    public async Task ChangesNoPlace_WhenMeetDoesNotCalculatePlaces()
    {
        // Arrange
        (int meetId, string meetSlug) = await CreateMeetAsync(calcPlaces: false);
        int first = await AddLifterAsync(meetId, "open", squat: 200m, bench: 130m, deadlift: 250m);
        int second = await AddLifterAsync(meetId, "open", squat: 180m, bench: 110m, deadlift: 210m);

        IReadOnlyList<MeetParticipation> before = await GetParticipationsAsync(meetSlug);

        // Act
        await UpdateAgeCategoryAsync(meetId, first, "junior");

        // Assert
        IReadOnlyList<MeetParticipation> after = await GetParticipationsAsync(meetSlug);
        RankOf(after, first).ShouldBe(RankOf(before, first));
        RankOf(after, second).ShouldBe(RankOf(before, second));
    }

    private static int RankOf(IReadOnlyList<MeetParticipation> participations, int participationId) =>
        participations.Single(p => p.ParticipationId == participationId).Rank;

    private async Task<IReadOnlyList<MeetParticipation>> GetParticipationsAsync(string meetSlug)
    {
        IReadOnlyList<MeetParticipation>? participations = await _authorizedHttpClient
            .GetFromJsonAsync<IReadOnlyList<MeetParticipation>>($"/meets/{meetSlug}/participations", CancellationToken.None);

        participations.ShouldNotBeNull();
        return participations;
    }

    private async Task UpdateAgeCategoryAsync(int meetId, int participationId, string ageCategorySlug)
    {
        HttpResponseMessage response = await _authorizedHttpClient.PatchAsJsonAsync(
            $"/meets/{meetId}/participations/{participationId}/age-category",
            new UpdateAgeCategoryCommand(ageCategorySlug),
            CancellationToken.None);

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    private async Task<(int MeetId, string MeetSlug)> CreateMeetAsync(bool calcPlaces)
    {
        CreateMeetCommand command = new CreateMeetCommandBuilder().WithCalcPlaces(calcPlaces).WithShowTeamPoints(calcPlaces).Build();

        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync("/meets", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        string slug = response.Headers.Location!.ToString().TrimStart('/');

        MeetDetails? details = await _authorizedHttpClient.GetFromJsonAsync<MeetDetails>($"/meets/{slug}", CancellationToken.None);

        _meets.Add((details!.MeetId, slug));
        return (details.MeetId, slug);
    }

    private async Task<int> AddLifterAsync(int meetId, string ageCategorySlug, decimal squat, decimal bench, decimal deadlift)
    {
        CreateAthleteCommand athleteCommand = new CreateAthleteCommandBuilder().WithCountryCode("NOR").Build();
        HttpResponseMessage athleteResponse = await _authorizedHttpClient.PostAsJsonAsync("/athletes", athleteCommand, CancellationToken.None);
        athleteResponse.EnsureSuccessStatusCode();

        string athleteSlug = Slug.Create($"{athleteCommand.FirstName} {athleteCommand.LastName}");
        _athleteSlugs.Add(athleteSlug);

        AddParticipantCommand command = new AddParticipantCommandBuilder()
            .WithAthleteSlug(athleteSlug)
            .WithBodyWeight(80.5m)
            .WithAgeCategorySlug(ageCategorySlug)
            .Build();

        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(
            $"/meets/{meetId}/participants", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        AddParticipantResponse? result = await response.Content.ReadFromJsonAsync<AddParticipantResponse>(CancellationToken.None);
        int participationId = result!.ParticipationId;
        _participations.Add((meetId, participationId));

        await RecordAttemptAsync(meetId, participationId, Discipline.Squat, squat);
        await RecordAttemptAsync(meetId, participationId, Discipline.Bench, bench);
        await RecordAttemptAsync(meetId, participationId, Discipline.Deadlift, deadlift);

        return participationId;
    }

    private async Task RecordAttemptAsync(int meetId, int participationId, Discipline discipline, decimal weight)
    {
        RecordAttemptCommand command = new RecordAttemptCommandBuilder().WithWeight(weight).WithGood(true).Build();

        HttpResponseMessage response = await _authorizedHttpClient.PutAsJsonAsync(
            $"/meets/{meetId}/participants/{participationId}/attempts/{(int)discipline}/1",
            command,
            CancellationToken.None);

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }
}
