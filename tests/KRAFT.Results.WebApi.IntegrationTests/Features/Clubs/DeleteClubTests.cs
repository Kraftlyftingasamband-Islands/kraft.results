using System.Net;
using System.Net.Http.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Contracts.Clubs;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.WebApi.Features.Attempts;
using KRAFT.Results.WebApi.Features.Clubs;
using KRAFT.Results.WebApi.Features.Participations;
using KRAFT.Results.WebApi.IntegrationTests.Builders;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.IntegrationTests.Features.Clubs.ClubAdmins;
using KRAFT.Results.WebApi.ValueObjects;

using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Clubs;

[Collection(nameof(ClubsCollection))]
public sealed class DeleteClubTests(CollectionFixture fixture) : IAsyncLifetime
{
    private const string BasePath = "/teams";

    // https://learn.microsoft.com/sql/relational-databases/errors-events/mssqlserver-547-database-engine-error
    private const int ForeignKeyViolationErrorNumber = 547;

    private readonly HttpClient _authorizedHttpClient = fixture.CreateAuthorizedHttpClient();
    private readonly HttpClient _nonAdminHttpClient = fixture.CreateNonAdminAuthorizedHttpClient();
    private readonly HttpClient _unauthorizedHttpClient = fixture.Factory!.CreateClient();
    private readonly List<(int MeetId, int ParticipationId)> _participations = [];
    private readonly List<string> _meetSlugs = [];
    private readonly List<string> _athleteSlugs = [];
    private readonly List<string> _clubSlugs = [];

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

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

        foreach (string slug in _clubSlugs)
        {
            await _authorizedHttpClient.DeleteAsync($"{BasePath}/{slug}", CancellationToken.None);
        }

        _authorizedHttpClient.Dispose();
        _nonAdminHttpClient.Dispose();
        _unauthorizedHttpClient.Dispose();
    }

    [Fact]
    public async Task ReturnsNoContent_WhenSuccessful()
    {
        // Arrange
        string slug = await CreateClubAsync();

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.DeleteAsync($"{BasePath}/{slug}", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task ReturnsNotFound_WithErrorCode_WhenTeamDoesNotExist()
    {
        // Act
        HttpResponseMessage response = await _authorizedHttpClient.DeleteAsync($"{BasePath}/non-existent-slug", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        ErrorResponse? error = await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None);
        error.ShouldNotBeNull();
        error.Code.ShouldBe("Teams.NotFound");
    }

    [Fact]
    public async Task ReturnsConflict_WithErrorCode_WhenTeamHasAthletes()
    {
        // Arrange
        (string slug, int clubId) = await CreateClubWithIdAsync();

        CreateAthleteCommand athleteCommand = new CreateAthleteCommandBuilder()
            .WithClubId(clubId)
            .Build();
        HttpResponseMessage athleteResponse = await _authorizedHttpClient.PostAsJsonAsync("/athletes", athleteCommand, CancellationToken.None);
        athleteResponse.EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.DeleteAsync($"{BasePath}/{slug}", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        ErrorResponse? error = await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None);
        error.ShouldNotBeNull();
        error.Code.ShouldBe("Teams.HasAthletes");
    }

    [Fact]
    public async Task ReturnsConflict_WithErrorCode_WhenClubIsOnlyInAnAthletesPastClubHistory()
    {
        // Arrange
        (string slug, int clubId) = await CreateClubWithIdAsync();
        _clubSlugs.Add(slug);

        CreateAthleteCommand athleteCommand = new CreateAthleteCommandBuilder().Build();
        HttpResponseMessage athleteResponse = await _authorizedHttpClient.PostAsJsonAsync("/athletes", athleteCommand, CancellationToken.None);
        athleteResponse.EnsureSuccessStatusCode();
        string athleteSlug = Slug.Create($"{athleteCommand.FirstName} {athleteCommand.LastName}");
        _athleteSlugs.Add(athleteSlug);

        HttpResponseMessage entryResponse = await _authorizedHttpClient.PostAsJsonAsync(
            $"/athletes/{athleteSlug}/clubhistory",
            new AddClubHistoryEntryCommand(clubId, new DateOnly(2000, 1, 1), HasBoardExemption: false),
            CancellationToken.None);
        entryResponse.EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.DeleteAsync($"{BasePath}/{slug}", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        ErrorResponse? error = await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None);
        error.ShouldNotBeNull();
        error.Code.ShouldBe("Teams.HasAthletes");
    }

    [Fact]
    public async Task ReturnsConflict_WithErrorCode_WhenClubHasOnlyAnEndedClubAdminRecord()
    {
        // Arrange
        (string slug, int clubId) = await CreateClubWithIdAsync();
        (int userId, _) = await ClubAdminTestApi.CreateUserAsync(_authorizedHttpClient);
        await ClubAdminTestApi.AppointAsync(_authorizedHttpClient, userId, clubId);
        (await ClubAdminTestApi.ChangeAsync(_authorizedHttpClient, userId, null, confirmed: true)).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.DeleteAsync($"{BasePath}/{slug}", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        ErrorResponse? error = await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None);
        error.ShouldNotBeNull();
        error.Code.ShouldBe("Teams.HasAdmins");
    }

    [Fact]
    public async Task ReturnsConflict_WithErrorCode_WhenTeamHasParticipationsButNoAthletes()
    {
        // Arrange
        (string slug, int clubId) = await CreateClubWithIdAsync();
        _clubSlugs.Add(slug);
        int participationId = await AddParticipationWithAttemptAsync(clubId);

        // A result takes its club from the history, so a club with results and no members exists only for athletes
        // registered before the history, who have no entries.
        string athleteSlug = _athleteSlugs[^1];
        await fixture.ExecuteSqlAsync($"DELETE FROM ClubHistory WHERE AthleteId = (SELECT AthleteId FROM Athletes WHERE Slug = {athleteSlug})");

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.DeleteAsync($"{BasePath}/{slug}", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        ErrorResponse? error = await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None);
        error.ShouldNotBeNull();
        error.Code.ShouldBe("Teams.HasParticipations");

        await using AsyncServiceScope scope = fixture.Factory!.Services.CreateAsyncScope();
        ResultsDbContext dbContext = scope.ServiceProvider.GetRequiredService<ResultsDbContext>();
        (await dbContext.Set<Club>().AnyAsync(c => c.ClubId == clubId, CancellationToken.None)).ShouldBeTrue();
        (await dbContext.Set<Participation>().AnyAsync(p => p.ParticipationId == participationId && p.ClubId == clubId, CancellationToken.None)).ShouldBeTrue();
        (await dbContext.Set<Attempt>().AnyAsync(a => a.ParticipationId == participationId, CancellationToken.None)).ShouldBeTrue();
    }

    [Fact]
    public async Task DatabaseRefusesToDeleteTeam_WhenTeamIsInAnAthletesClubHistory()
    {
        // Arrange
        (string slug, int clubId) = await CreateClubWithIdAsync();
        _clubSlugs.Add(slug);

        CreateAthleteCommand athleteCommand = new CreateAthleteCommandBuilder()
            .WithClubId(clubId)
            .Build();
        HttpResponseMessage athleteResponse = await _authorizedHttpClient.PostAsJsonAsync("/athletes", athleteCommand, CancellationToken.None);
        athleteResponse.EnsureSuccessStatusCode();
        _athleteSlugs.Add(Slug.Create($"{athleteCommand.FirstName} {athleteCommand.LastName}"));

        // Act
        SqlException exception = await Should.ThrowAsync<SqlException>(
            () => fixture.ExecuteSqlAsync($"DELETE FROM Teams WHERE TeamId = {clubId}"));

        // Assert
        exception.Number.ShouldBe(ForeignKeyViolationErrorNumber);
    }

    [Fact]
    public async Task DatabaseRefusesToDeleteTeam_WhenTeamHasParticipations()
    {
        // Arrange
        (string slug, int clubId) = await CreateClubWithIdAsync();
        _clubSlugs.Add(slug);
        int participationId = await AddParticipationWithAttemptAsync(clubId);

        // Act
        SqlException exception = await Should.ThrowAsync<SqlException>(
            () => fixture.ExecuteSqlAsync($"DELETE FROM Teams WHERE TeamId = {clubId}"));

        // Assert
        exception.Number.ShouldBe(ForeignKeyViolationErrorNumber);
        await using AsyncServiceScope scope = fixture.Factory!.Services.CreateAsyncScope();
        ResultsDbContext dbContext = scope.ServiceProvider.GetRequiredService<ResultsDbContext>();
        (await dbContext.Set<Participation>().AnyAsync(p => p.ParticipationId == participationId, CancellationToken.None)).ShouldBeTrue();
    }

    [Fact]
    public async Task ReturnsForbidden_WhenUserIsNotAdmin()
    {
        // Arrange
        string slug = await CreateClubAsync();

        // Act
        HttpResponseMessage response = await _nonAdminHttpClient.DeleteAsync($"{BasePath}/{slug}", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ReturnsUnauthorized_WhenNotAuthenticated()
    {
        // Act
        HttpResponseMessage response = await _unauthorizedHttpClient.DeleteAsync($"{BasePath}/some-slug", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    private async Task<int> AddParticipationWithAttemptAsync(int clubId)
    {
        CreateAthleteCommand athleteCommand = new CreateAthleteCommandBuilder().Build();
        HttpResponseMessage athleteResponse = await _authorizedHttpClient.PostAsJsonAsync("/athletes", athleteCommand, CancellationToken.None);
        athleteResponse.EnsureSuccessStatusCode();
        string athleteSlug = Slug.Create($"{athleteCommand.FirstName} {athleteCommand.LastName}");
        _athleteSlugs.Add(athleteSlug);

        CreateMeetCommand meetCommand = new CreateMeetCommandBuilder().Build();
        HttpResponseMessage meetResponse = await _authorizedHttpClient.PostAsJsonAsync("/meets", meetCommand, CancellationToken.None);
        meetResponse.EnsureSuccessStatusCode();
        string meetSlug = meetResponse.Headers.Location!.ToString().TrimStart('/');
        _meetSlugs.Add(meetSlug);
        MeetDetails? meet = await _authorizedHttpClient.GetFromJsonAsync<MeetDetails>($"/meets/{meetSlug}", CancellationToken.None);
        int meetId = meet!.MeetId;

        await ClubHistorySeeding.GiveClubAtMeetAsync(fixture, _authorizedHttpClient, athleteSlug, clubId, meetId);

        AddParticipantCommand participantCommand = new AddParticipantCommandBuilder()
            .WithAthleteSlug(athleteSlug)
            .Build();
        HttpResponseMessage participantResponse = await _authorizedHttpClient.PostAsJsonAsync(
            $"/meets/{meetId}/participants", participantCommand, CancellationToken.None);
        participantResponse.EnsureSuccessStatusCode();
        AddParticipantResponse? participant = await participantResponse.Content.ReadFromJsonAsync<AddParticipantResponse>(CancellationToken.None);
        int participationId = participant!.ParticipationId;
        _participations.Add((meetId, participationId));

        RecordAttemptCommand attemptCommand = new RecordAttemptCommandBuilder().Build();
        HttpResponseMessage attemptResponse = await _authorizedHttpClient.PutAsJsonAsync(
            $"/meets/{meetId}/participants/{participationId}/attempts/{(int)Discipline.Squat}/1",
            attemptCommand,
            CancellationToken.None);
        attemptResponse.EnsureSuccessStatusCode();

        return participationId;
    }

    private async Task<string> CreateClubAsync()
    {
        (string slug, _) = await CreateClubWithIdAsync();
        return slug;
    }

    private async Task<(string Slug, int ClubId)> CreateClubWithIdAsync()
    {
        CreateClubCommand createCommand = new CreateClubCommandBuilder().Build();
        HttpResponseMessage createResponse = await _authorizedHttpClient.PostAsJsonAsync(BasePath, createCommand, CancellationToken.None);
        createResponse.EnsureSuccessStatusCode();

        string? location = createResponse.Headers.Location?.ToString();
        location.ShouldNotBeNull();
        int clubId = int.Parse(location.TrimStart('/'), System.Globalization.CultureInfo.InvariantCulture);

        List<ClubSummary>? clubs = await _authorizedHttpClient.GetFromJsonAsync<List<ClubSummary>>(BasePath, CancellationToken.None);
        ClubSummary club = clubs!.First(t => t.ShortTitle == createCommand.TitleShort);

        return (club.Slug, clubId);
    }
}
