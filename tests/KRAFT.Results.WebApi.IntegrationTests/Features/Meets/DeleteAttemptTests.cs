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

[Collection(nameof(RecordAttemptsCollection))]
public sealed class DeleteAttemptTests(CollectionFixture fixture) : IAsyncLifetime
{
    private const int NonExistentParticipationId = 99999;

    private readonly HttpClient _authorizedHttpClient = fixture.CreateAuthorizedHttpClient();
    private readonly HttpClient _unauthorizedHttpClient = fixture.Factory!.CreateClient();
    private readonly HttpClient _nonAdminHttpClient = fixture.CreateNonAdminAuthorizedHttpClient();
    private readonly List<string> _athleteSlugs = [];
    private readonly List<string> _meetSlugs = [];
    private readonly List<(int MeetId, int ParticipationId)> _participations = [];
    private int _meetId;
    private string _meetSlug = string.Empty;

    public async ValueTask InitializeAsync()
    {
        (_meetId, _meetSlug) = await CreateMeetAsync();
    }

    public async ValueTask DisposeAsync()
    {
        foreach ((int meetId, int participationId) in _participations)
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
        _unauthorizedHttpClient.Dispose();
        _nonAdminHttpClient.Dispose();
    }

    [Fact]
    public async Task ReturnsNoContentAndRemovesAttempt_WhenAttemptExists()
    {
        // Arrange
        int participationId = await AddParticipantAsync(_meetId);
        await RecordAttemptAsync(_meetId, participationId, Discipline.Squat, 1, 100.0m, true);
        await RecordAttemptAsync(_meetId, participationId, Discipline.Squat, 2, 110.0m, true);
        await RecordAttemptAsync(_meetId, participationId, Discipline.Bench, 1, 60.0m, true);
        await RecordAttemptAsync(_meetId, participationId, Discipline.Deadlift, 1, 150.0m, true);

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.DeleteAsync(
            Path(_meetId, participationId, Discipline.Squat, 2), CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        MeetParticipation participation = await GetParticipationAsync(_meetSlug, participationId);
        participation.Attempts.ShouldNotContain(a => a.Discipline == Discipline.Squat && a.Round == 2);
        participation.Total.ShouldBe(310.0m);
    }

    [Fact]
    public async Task AllowsDeletingFirstRound_WhenLaterRoundsExist()
    {
        // Arrange
        int participationId = await AddParticipantAsync(_meetId);
        await RecordAttemptAsync(_meetId, participationId, Discipline.Squat, 1, 100.0m, true);
        await RecordAttemptAsync(_meetId, participationId, Discipline.Squat, 2, 110.0m, true);
        await RecordAttemptAsync(_meetId, participationId, Discipline.Squat, 3, 120.0m, true);

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.DeleteAsync(
            Path(_meetId, participationId, Discipline.Squat, 1), CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        MeetParticipation participation = await GetParticipationAsync(_meetSlug, participationId);
        participation.Attempts.Select(a => a.Round).ShouldBe([(short)2, (short)3], ignoreOrder: true);
    }

    [Fact]
    public async Task ReranksAndDisqualifies_WhenOnlyGoodLiftOfDisciplineIsDeleted()
    {
        // Arrange
        (int meetId, string meetSlug) = await CreateMeetAsync();
        int leaderId = await AddParticipantAsync(meetId);
        int runnerUpId = await AddParticipantAsync(meetId);
        await RecordFullTotalAsync(meetId, leaderId, 100.0m, 50.0m, 150.0m);
        await RecordFullTotalAsync(meetId, runnerUpId, 80.0m, 40.0m, 120.0m);

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.DeleteAsync(
            Path(meetId, leaderId, Discipline.Bench, 1), CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        MeetParticipation leader = await GetParticipationAsync(meetSlug, leaderId);
        MeetParticipation runnerUp = await GetParticipationAsync(meetSlug, runnerUpId);
        leader.Disqualified.ShouldBeTrue();
        leader.Total.ShouldBe(0m);
        leader.Rank.ShouldBe(0);
        runnerUp.Rank.ShouldBe(1);

        Dictionary<int, int?> teamPoints = await GetTeamPointsAsync(leaderId, runnerUpId);
        teamPoints[leaderId].ShouldBe(0);
        teamPoints[runnerUpId].ShouldBe(12);
    }

    [Fact]
    public async Task ResetsToNewlyAddedState_WhenLastAttemptIsDeleted()
    {
        // Arrange
        int participationId = await AddParticipantAsync(_meetId);
        await RecordAttemptAsync(_meetId, participationId, Discipline.Squat, 1, 100.0m, true);

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.DeleteAsync(
            Path(_meetId, participationId, Discipline.Squat, 1), CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        MeetParticipation participation = await GetParticipationAsync(_meetSlug, participationId);
        participation.Attempts.ShouldBeEmpty();
        participation.Total.ShouldBe(0m);
        participation.Rank.ShouldBe(0);
        participation.Disqualified.ShouldBeFalse();
    }

    [Fact]
    public async Task ReturnsNoContentAndChangesNothing_WhenNoAttemptInSlot()
    {
        // Arrange
        int participationId = await AddParticipantAsync(_meetId);
        await RecordAttemptAsync(_meetId, participationId, Discipline.Squat, 1, 100.0m, true);

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.DeleteAsync(
            Path(_meetId, participationId, Discipline.Bench, 2), CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        MeetParticipation participation = await GetParticipationAsync(_meetSlug, participationId);
        MeetAttempt attempt = participation.Attempts.ShouldHaveSingleItem();
        attempt.Discipline.ShouldBe(Discipline.Squat);
        attempt.Weight.ShouldBe(100.0m);
    }

    [Fact]
    public async Task ReturnsNotFound_WhenParticipationDoesNotExist()
    {
        // Act
        HttpResponseMessage response = await _authorizedHttpClient.DeleteAsync(
            Path(_meetId, NonExistentParticipationId, Discipline.Squat, 1), CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        ErrorResponse? error = await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None);
        error.ShouldNotBeNull();
        error.Code.ShouldBe("Meets.ParticipationNotFound");
    }

    [Fact]
    public async Task ReturnsNotFoundAndKeepsAttempt_WhenParticipationBelongsToAnotherMeet()
    {
        // Arrange
        (int otherMeetId, string otherMeetSlug) = await CreateMeetAsync();
        int participationId = await AddParticipantAsync(otherMeetId);
        await RecordAttemptAsync(otherMeetId, participationId, Discipline.Squat, 1, 100.0m, true);

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.DeleteAsync(
            Path(_meetId, participationId, Discipline.Squat, 1), CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        MeetParticipation participation = await GetParticipationAsync(otherMeetSlug, participationId);
        participation.Attempts.ShouldHaveSingleItem();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(99)]
    public async Task ReturnsBadRequest_WhenDisciplineIsInvalid(int discipline)
    {
        // Arrange
        int participationId = await AddParticipantAsync(_meetId);

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.DeleteAsync(
            Path(_meetId, participationId, (Discipline)discipline, 1), CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        ErrorResponse? error = await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None);
        error.ShouldNotBeNull();
        error.Code.ShouldBe("Meets.InvalidDiscipline");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(4)]
    public async Task ReturnsBadRequest_WhenRoundIsInvalid(int round)
    {
        // Arrange
        int participationId = await AddParticipantAsync(_meetId);

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.DeleteAsync(
            Path(_meetId, participationId, Discipline.Squat, round), CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        ErrorResponse? error = await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None);
        error.ShouldNotBeNull();
        error.Code.ShouldBe("Meets.InvalidRound");
    }

    [Fact]
    public async Task ReturnsUnauthorized_WhenNotAuthenticated()
    {
        // Act
        HttpResponseMessage response = await _unauthorizedHttpClient.DeleteAsync(
            Path(_meetId, NonExistentParticipationId, Discipline.Squat, 1), CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ReturnsForbidden_WhenNotAdmin()
    {
        // Act
        HttpResponseMessage response = await _nonAdminHttpClient.DeleteAsync(
            Path(_meetId, NonExistentParticipationId, Discipline.Squat, 1), CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    private static string Path(int meetId, int participationId, Discipline discipline, int round) =>
        $"/meets/{meetId}/participants/{participationId}/attempts/{(int)discipline}/{round}";

    private async Task<(int MeetId, string MeetSlug)> CreateMeetAsync()
    {
        CreateMeetCommand command = new CreateMeetCommandBuilder().Build();

        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync("/meets", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        string slug = response.Headers.Location!.ToString().TrimStart('/');
        _meetSlugs.Add(slug);

        MeetDetails? details = await _authorizedHttpClient.GetFromJsonAsync<MeetDetails>($"/meets/{slug}", CancellationToken.None);

        return (details!.MeetId, slug);
    }

    private async Task<int> AddParticipantAsync(int meetId)
    {
        CreateAthleteCommand athleteCommand = new CreateAthleteCommandBuilder().WithCountryCode("NOR").Build();
        HttpResponseMessage athleteResponse = await _authorizedHttpClient.PostAsJsonAsync("/athletes", athleteCommand, CancellationToken.None);
        athleteResponse.EnsureSuccessStatusCode();

        string athleteSlug = Slug.Create($"{athleteCommand.FirstName} {athleteCommand.LastName}");
        _athleteSlugs.Add(athleteSlug);

        AddParticipantCommand participantCommand = new AddParticipantCommandBuilder()
            .WithAthleteSlug(athleteSlug)
            .WithBodyWeight(80.5m)
            .Build();

        HttpResponseMessage participantResponse = await _authorizedHttpClient.PostAsJsonAsync(
            $"/meets/{meetId}/participants", participantCommand, CancellationToken.None);
        participantResponse.EnsureSuccessStatusCode();

        AddParticipantResponse? result = await participantResponse.Content.ReadFromJsonAsync<AddParticipantResponse>(CancellationToken.None);
        _participations.Add((meetId, result!.ParticipationId));

        return result.ParticipationId;
    }

    private async Task RecordFullTotalAsync(int meetId, int participationId, decimal squat, decimal bench, decimal deadlift)
    {
        await RecordAttemptAsync(meetId, participationId, Discipline.Squat, 1, squat, true);
        await RecordAttemptAsync(meetId, participationId, Discipline.Bench, 1, bench, true);
        await RecordAttemptAsync(meetId, participationId, Discipline.Deadlift, 1, deadlift, true);
    }

    private async Task RecordAttemptAsync(int meetId, int participationId, Discipline discipline, int round, decimal weight, bool good)
    {
        RecordAttemptCommand command = new RecordAttemptCommandBuilder()
            .WithWeight(weight)
            .WithGood(good)
            .Build();

        HttpResponseMessage response = await _authorizedHttpClient.PutAsJsonAsync(
            Path(meetId, participationId, discipline, round), command, CancellationToken.None);

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    private async Task<MeetParticipation> GetParticipationAsync(string meetSlug, int participationId)
    {
        IReadOnlyList<MeetParticipation>? participations = await _authorizedHttpClient
            .GetFromJsonAsync<IReadOnlyList<MeetParticipation>>($"/meets/{meetSlug}/participations", CancellationToken.None);

        participations.ShouldNotBeNull();
        MeetParticipation? participation = participations.FirstOrDefault(p => p.ParticipationId == participationId);
        participation.ShouldNotBeNull();

        return participation;
    }

    // No read endpoint exposes per-participation TeamPoints.
    private async Task<Dictionary<int, int?>> GetTeamPointsAsync(params int[] participationIds)
    {
        await using AsyncServiceScope scope = fixture.Factory!.Services.CreateAsyncScope();
        ResultsDbContext dbContext = scope.ServiceProvider.GetRequiredService<ResultsDbContext>();

        return await dbContext.Set<Participation>()
            .Where(p => participationIds.Contains(p.ParticipationId))
            .ToDictionaryAsync(p => p.ParticipationId, p => p.TeamPoints, CancellationToken.None);
    }
}
