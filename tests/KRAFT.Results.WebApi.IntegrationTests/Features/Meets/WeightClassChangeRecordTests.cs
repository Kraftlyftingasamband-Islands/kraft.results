using System.Net;
using System.Net.Http.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Records;
using KRAFT.Results.WebApi.Features.Records.ComputeRecords;
using KRAFT.Results.WebApi.IntegrationTests.Builders;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.ValueObjects;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Meets;

[Collection(nameof(WeightClassChangeRecordTestsCollection))]
public sealed class WeightClassChangeRecordTests(CollectionFixture fixture) : IAsyncLifetime
{
    private static readonly DateOnly MeetDate = new(2025, 3, 15);
    private static readonly DateOnly OpenDateOfBirth = new(1995, 1, 1);
    private static readonly DateOnly JuniorDateOfBirth = new(2004, 1, 1);

    private readonly List<string> _athleteSlugs = [];
    private readonly List<string> _meetSlugs = [];
    private readonly List<(int MeetId, int ParticipationId)> _participations = [];
    private HttpClient _authorizedHttpClient = null!;
    private RecordComputationChannel _channel = null!;

    public ValueTask InitializeAsync()
    {
        (_authorizedHttpClient, _channel) = fixture.CreateAuthorizedHttpClientWithRecordComputation();
        return ValueTask.CompletedTask;
    }

    public async ValueTask DisposeAsync()
    {
        foreach ((int meetId, int participationId) in Enumerable.Reverse(_participations))
        {
            await _authorizedHttpClient.DeleteAsync($"/meets/{meetId}/participants/{participationId}", CancellationToken.None);
        }

        await _channel.WaitUntilDrainedAsync(CancellationToken.None);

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
    public async Task MovesRecordsToNewClass_WhenBodyWeightChangesClass()
    {
        // Arrange
        (int meetId, string meetSlug) = await CreateMeetAsync();
        (string previousHolder, int previousHolderId) = await AddLifterAsync(meetId, OpenDateOfBirth, "open", 80.5m, extra: 0m);
        (string mover, int moverId) = await AddLifterAsync(meetId, OpenDateOfBirth, "open", 80.5m, extra: 10m);

        (await HeldClassesAsync(mover, "open")).ShouldBe(["83"]);

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.PatchAsJsonAsync(
            $"/meets/{meetId}/participations/{moverId}",
            new UpdateParticipationCommand(90m, null, null),
            CancellationToken.None);
        await _channel.WaitUntilDrainedAsync(TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await HeldClassesAsync(mover, "open")).ShouldBe(["93"]);
        (await HeldClassesAsync(previousHolder, "open")).ShouldBe(["83"]);
        RankOf(await GetParticipationsAsync(meetSlug), previousHolderId).ShouldBe(1);
    }

    [Fact]
    public async Task MovesRecordsToNewClass_WhenAgeCategoryChangesClass()
    {
        // Arrange
        (int meetId, string _) = await CreateMeetAsync();
        (string previousHolder, int _) = await AddLifterAsync(meetId, JuniorDateOfBirth, "junior", 70m, extra: 0m);
        (string mover, int moverId) = await AddLifterAsync(meetId, JuniorDateOfBirth, "junior", 70m, extra: 10m);

        (await HeldClassesAsync(mover, "junior")).ShouldBe(["74"]);

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.PatchAsJsonAsync(
            $"/meets/{meetId}/participations/{moverId}",
            new UpdateParticipationCommand(70m, null, "open"),
            CancellationToken.None);
        await _channel.WaitUntilDrainedAsync(TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await HeldClassesAsync(mover, "junior")).ShouldBe(["83"]);
        (await HeldClassesAsync(previousHolder, "junior")).ShouldBe(["74"]);
    }

    private static int RankOf(IReadOnlyList<MeetParticipation> participations, int participationId) =>
        participations.Single(p => p.ParticipationId == participationId).Rank;

    private async Task<List<string>> HeldClassesAsync(string athleteSlug, string ageCategory)
    {
        List<RecordGroup>? groups = await _authorizedHttpClient.GetFromJsonAsync<List<RecordGroup>>(
            $"/records?gender=m&ageCategory={ageCategory}&equipmentType=classic&era=current-era",
            CancellationToken.None);

        groups.ShouldNotBeNull();
        return groups
            .SelectMany(g => g.Records)
            .Where(r => r.AthleteSlug == athleteSlug)
            .Select(r => r.WeightCategory)
            .Distinct()
            .ToList();
    }

    private async Task<List<MeetParticipation>> GetParticipationsAsync(string meetSlug)
    {
        List<MeetParticipation>? participations = await _authorizedHttpClient.GetFromJsonAsync<List<MeetParticipation>>(
            $"/meets/{meetSlug}/participations",
            CancellationToken.None);

        participations.ShouldNotBeNull();
        return participations;
    }

    private async Task<(int MeetId, string MeetSlug)> CreateMeetAsync()
    {
        CreateMeetCommand command = new CreateMeetCommandBuilder()
            .WithStartDate(MeetDate)
            .WithIsRaw(true)
            .WithRecordsPossible(true)
            .Build();

        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync("/meets", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        string slug = response.Headers.Location!.ToString().TrimStart('/');
        _meetSlugs.Add(slug);

        MeetDetails? details = await _authorizedHttpClient.GetFromJsonAsync<MeetDetails>($"/meets/{slug}", CancellationToken.None);
        return (details!.MeetId, slug);
    }

    private async Task<(string AthleteSlug, int ParticipationId)> AddLifterAsync(
        int meetId,
        DateOnly dateOfBirth,
        string ageCategorySlug,
        decimal bodyWeight,
        decimal extra)
    {
        CreateAthleteCommand athleteCommand = new CreateAthleteCommandBuilder()
            .WithGender("m")
            .WithDateOfBirth(dateOfBirth)
            .WithCountryCode("ISL")
            .Build();

        HttpResponseMessage athleteResponse = await _authorizedHttpClient.PostAsJsonAsync("/athletes", athleteCommand, CancellationToken.None);
        athleteResponse.EnsureSuccessStatusCode();

        string athleteSlug = Slug.Create($"{athleteCommand.FirstName} {athleteCommand.LastName}");
        _athleteSlugs.Add(athleteSlug);

        AddParticipantCommand command = new AddParticipantCommandBuilder()
            .WithAthleteSlug(athleteSlug)
            .WithBodyWeight(bodyWeight)
            .WithAgeCategorySlug(ageCategorySlug)
            .Build();

        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync($"/meets/{meetId}/participants", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        AddParticipantResponse? result = await response.Content.ReadFromJsonAsync<AddParticipantResponse>(CancellationToken.None);
        int participationId = result!.ParticipationId;
        _participations.Add((meetId, participationId));

        await RecordAttemptAsync(meetId, participationId, Discipline.Squat, 200m + extra);
        await RecordAttemptAsync(meetId, participationId, Discipline.Bench, 130m + extra);
        await RecordAttemptAsync(meetId, participationId, Discipline.Deadlift, 250m + extra);
        await _channel.WaitUntilDrainedAsync(TestContext.Current.CancellationToken);

        return (athleteSlug, participationId);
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
