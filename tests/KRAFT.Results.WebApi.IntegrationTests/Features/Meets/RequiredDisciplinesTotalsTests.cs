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

[Collection(nameof(RecordAttemptsCollection))]
public sealed class RequiredDisciplinesTotalsTests(CollectionFixture fixture) : IAsyncLifetime
{
    private const int BenchpressMeetTypeId = 2;
    private const int DeadliftMeetTypeId = 3;
    private const int PushPullMeetTypeId = 5;

    private readonly HttpClient _client = fixture.CreateAuthorizedHttpClient();
    private readonly List<string> _meetSlugs = [];
    private readonly List<(int MeetId, int ParticipationId)> _participations = [];

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public async ValueTask DisposeAsync()
    {
        foreach ((int meetId, int participationId) in _participations)
        {
            await _client.DeleteAsync($"/meets/{meetId}/participants/{participationId}", CancellationToken.None);
        }

        foreach (string slug in _meetSlugs)
        {
            await _client.DeleteAsync($"/meets/{slug}", CancellationToken.None);
        }

        _client.Dispose();
    }

    [Fact]
    public async Task RanksFirstWithBenchTotal_InBenchpressMeet()
    {
        // Arrange
        (int meetId, string slug) = await CreateMeetAsync(BenchpressMeetTypeId);
        int participationId = await AddParticipantAsync(meetId);

        // Act
        await RecordAsync(meetId, participationId, Discipline.Bench, 1, 100m);
        await RecordAsync(meetId, participationId, Discipline.Bench, 2, 110m);

        // Assert
        MeetParticipation participation = await SingleParticipationAsync(slug);
        participation.Total.ShouldBe(110m);
        participation.Disqualified.ShouldBeFalse();
        participation.Rank.ShouldBe(1);
    }

    [Fact]
    public async Task RanksFirstWithBenchAndDeadliftTotal_InPushPullMeet()
    {
        // Arrange
        (int meetId, string slug) = await CreateMeetAsync(PushPullMeetTypeId);
        int participationId = await AddParticipantAsync(meetId);

        // Act
        await RecordAsync(meetId, participationId, Discipline.Bench, 1, 100m);
        await RecordAsync(meetId, participationId, Discipline.Deadlift, 1, 200m);

        // Assert
        MeetParticipation participation = await SingleParticipationAsync(slug);
        participation.Total.ShouldBe(300m);
        participation.Disqualified.ShouldBeFalse();
        participation.Rank.ShouldBe(1);
    }

    [Fact]
    public async Task RanksFirstWithDeadliftTotal_InDeadliftMeet()
    {
        // Arrange
        (int meetId, string slug) = await CreateMeetAsync(DeadliftMeetTypeId);
        int participationId = await AddParticipantAsync(meetId);

        // Act
        await RecordAsync(meetId, participationId, Discipline.Deadlift, 1, 220m);

        // Assert
        MeetParticipation participation = await SingleParticipationAsync(slug);
        participation.Total.ShouldBe(220m);
        participation.Disqualified.ShouldBeFalse();
        participation.Rank.ShouldBe(1);
    }

    private async Task<MeetParticipation> SingleParticipationAsync(string slug)
    {
        IReadOnlyList<MeetParticipation>? participations = await _client
            .GetFromJsonAsync<IReadOnlyList<MeetParticipation>>(
                $"/meets/{slug}/participations", CancellationToken.None);

        participations.ShouldNotBeNull();
        return participations.ShouldHaveSingleItem();
    }

    private async Task<(int MeetId, string Slug)> CreateMeetAsync(int meetTypeId)
    {
        CreateMeetCommand command = new CreateMeetCommandBuilder().WithMeetTypeId(meetTypeId).Build();
        HttpResponseMessage response = await _client.PostAsJsonAsync("/meets", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        string slug = response.Headers.Location!.ToString().TrimStart('/');
        _meetSlugs.Add(slug);

        MeetDetails? details = await _client.GetFromJsonAsync<MeetDetails>($"/meets/{slug}", CancellationToken.None);
        return (details!.MeetId, slug);
    }

    private async Task<int> AddParticipantAsync(int meetId)
    {
        CreateAthleteCommand athleteCommand = new CreateAthleteCommandBuilder().WithCountryCode("NOR").Build();
        HttpResponseMessage athleteResponse = await _client.PostAsJsonAsync("/athletes", athleteCommand, CancellationToken.None);
        athleteResponse.EnsureSuccessStatusCode();

        AddParticipantCommand participantCommand = new AddParticipantCommandBuilder()
            .WithAthleteSlug(Slug.Create($"{athleteCommand.FirstName} {athleteCommand.LastName}"))
            .Build();

        HttpResponseMessage response = await _client.PostAsJsonAsync(
            $"/meets/{meetId}/participants", participantCommand, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        AddParticipantResponse? result = await response.Content.ReadFromJsonAsync<AddParticipantResponse>(CancellationToken.None);
        _participations.Add((meetId, result!.ParticipationId));
        return result.ParticipationId;
    }

    private async Task RecordAsync(int meetId, int participationId, Discipline discipline, int round, decimal weight)
    {
        RecordAttemptCommand command = new RecordAttemptCommandBuilder().WithWeight(weight).WithGood(true).Build();

        HttpResponseMessage response = await _client.PutAsJsonAsync(
            $"/meets/{meetId}/participants/{participationId}/attempts/{(int)discipline}/{round}",
            command,
            CancellationToken.None);

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }
}
