using System.Net;
using System.Net.Http.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.WebApi.Features.Athletes;
using KRAFT.Results.WebApi.IntegrationTests.Builders;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.ValueObjects;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Meets;

[Collection(nameof(MeetsCollection))]
public sealed class TypedPlaceTests(CollectionFixture fixture) : IAsyncLifetime
{
    private const int MissingParticipationId = 999_999;

    private readonly HttpClient _authorizedHttpClient = fixture.CreateAuthorizedHttpClient();
    private readonly HttpClient _unauthorizedHttpClient = fixture.Factory!.CreateClient();
    private readonly HttpClient _nonAdminHttpClient = fixture.CreateNonAdminAuthorizedHttpClient();
    private readonly HttpClient _noNameClaimHttpClient = fixture.CreateNoNameClaimHttpClient();
    private readonly List<string> _athleteSlugs = [];
    private readonly List<string> _meetSlugs = [];
    private readonly List<(int MeetId, int ParticipationId)> _participations = [];
    private readonly List<string> _bannedAthleteSlugs = [];
    private int _meetId;
    private string _meetSlug = string.Empty;
    private string _athleteSlug = string.Empty;
    private int _participationId;

    public async ValueTask InitializeAsync()
    {
        (_meetId, _meetSlug) = await CreateMeetAsync(calcPlaces: false);
        _athleteSlug = await CreateAthleteAsync();
        _participationId = await AddParticipantAsync(_meetId, _athleteSlug);
    }

    public async ValueTask DisposeAsync()
    {
        foreach (string slug in _bannedAthleteSlugs)
        {
            await fixture.ExecuteSqlAsync($"DELETE FROM Bans WHERE AthleteId = (SELECT AthleteId FROM Athletes WHERE Slug = {slug})");
        }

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
        _noNameClaimHttpClient.Dispose();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(99)]
    public async Task Put_StoresThePlace_ForALifterWithoutATotal(int place)
    {
        // Arrange

        // Act
        HttpResponseMessage response = await PutPlaceAsync(_authorizedHttpClient, _meetId, _participationId, place);

        // Assert
        StoredPlace stored = await ReadStoredAsync();
        response.ShouldSatisfyAllConditions(
            () => response.StatusCode.ShouldBe(HttpStatusCode.NoContent),
            () => stored.Place.ShouldBe(place));
    }

    [Fact]
    public async Task Put_ClearsTeamPointsAndStampsTheModifier()
    {
        // Arrange
        // Only old results carry team points at a meet without automatic places; no endpoint stores them there.
        await fixture.ExecuteSqlAsync($"UPDATE Participations SET TeamPoints = 12 WHERE ParticipationId = {_participationId}");
        StoredPlace before = await ReadStoredAsync();

        // Act
        await PutPlaceAsync(_authorizedHttpClient, _meetId, _participationId, 3);

        // Assert
        StoredPlace after = await ReadStoredAsync();
        after.ShouldSatisfyAllConditions(
            () => after.TeamPoints.ShouldBeNull(),
            () => after.ModifiedOn.ShouldBeGreaterThan(before.ModifiedOn),
            () => after.ModifiedBy.ShouldNotBeNullOrEmpty());
    }

    [Fact]
    public async Task Put_StoresThePlace_ForABombedOutLifter()
    {
        // Arrange
        await RecordAttemptAsync(Discipline.Squat, 1, 100.0m, good: false);
        await RecordAttemptAsync(Discipline.Squat, 2, 100.0m, good: false);
        await RecordAttemptAsync(Discipline.Squat, 3, 100.0m, good: false);

        // Act
        HttpResponseMessage response = await PutPlaceAsync(_authorizedHttpClient, _meetId, _participationId, 4);

        // Assert
        StoredPlace stored = await ReadStoredAsync();
        response.ShouldSatisfyAllConditions(
            () => response.StatusCode.ShouldBe(HttpStatusCode.NoContent),
            () => stored.Disqualified.ShouldBeTrue(),
            () => stored.Place.ShouldBe(4));
    }

    [Fact]
    public async Task Put_StoresThePlace_ForABannedLifter()
    {
        // Arrange
        await BanAthleteAsync();

        // Act
        HttpResponseMessage response = await PutPlaceAsync(_authorizedHttpClient, _meetId, _participationId, 2);

        // Assert
        StoredPlace stored = await ReadStoredAsync();
        response.ShouldSatisfyAllConditions(
            () => response.StatusCode.ShouldBe(HttpStatusCode.NoContent),
            () => stored.Place.ShouldBe(2));
    }

    [Fact]
    public async Task Delete_SetsPlaceToZero_WhenAPlaceIsStored()
    {
        // Arrange
        await PutPlaceAsync(_authorizedHttpClient, _meetId, _participationId, 3);

        // Act
        HttpResponseMessage response = await DeletePlaceAsync(_authorizedHttpClient, _meetId, _participationId);

        // Assert
        StoredPlace stored = await ReadStoredAsync();
        response.ShouldSatisfyAllConditions(
            () => response.StatusCode.ShouldBe(HttpStatusCode.NoContent),
            () => stored.Place.ShouldBe(0),
            () => stored.TeamPoints.ShouldBeNull());
    }

    [Fact]
    public async Task Delete_SetsPlaceToZero_ForANewlyAddedLifter()
    {
        // Arrange

        // Act
        HttpResponseMessage response = await DeletePlaceAsync(_authorizedHttpClient, _meetId, _participationId);

        // Assert
        StoredPlace stored = await ReadStoredAsync();
        response.ShouldSatisfyAllConditions(
            () => response.StatusCode.ShouldBe(HttpStatusCode.NoContent),
            () => stored.Place.ShouldBe(0));
    }

    [Fact]
    public async Task Delete_ChangesNothing_WhenPlaceIsAlreadyZero()
    {
        // Arrange
        await DeletePlaceAsync(_authorizedHttpClient, _meetId, _participationId);
        StoredPlace before = await ReadStoredAsync();

        // Act
        HttpResponseMessage response = await DeletePlaceAsync(_authorizedHttpClient, _meetId, _participationId);

        // Assert
        StoredPlace after = await ReadStoredAsync();
        response.ShouldSatisfyAllConditions(
            () => response.StatusCode.ShouldBe(HttpStatusCode.NoContent),
            () => after.ShouldBe(before));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(100)]
    public async Task Put_ReturnsPlaceOutOfRange_AndChangesNothing(int place)
    {
        // Arrange
        await PutPlaceAsync(_authorizedHttpClient, _meetId, _participationId, 5);
        StoredPlace before = await ReadStoredAsync();

        // Act
        HttpResponseMessage response = await PutPlaceAsync(_authorizedHttpClient, _meetId, _participationId, place);

        // Assert
        await ShouldBeErrorAsync(response, HttpStatusCode.BadRequest, "Meets.PlaceOutOfRange");
        (await ReadStoredAsync()).ShouldBe(before);
    }

    [Fact]
    public async Task Put_ReturnsPlaceOutOfRange_BeforeLookingUpTheParticipation()
    {
        // Arrange

        // Act
        HttpResponseMessage response = await PutPlaceAsync(_authorizedHttpClient, _meetId, MissingParticipationId, 0);

        // Assert
        await ShouldBeErrorAsync(response, HttpStatusCode.BadRequest, "Meets.PlaceOutOfRange");
    }

    [Fact]
    public async Task Put_ReturnsPlaceIsAutomatic_AndChangesNothing_WhenTheMeetCalculatesPlaces()
    {
        // Arrange
        (int meetId, int participationId) = await AddRankedParticipantAsync();
        StoredPlace before = await ReadStoredAsync(participationId);

        // Act
        HttpResponseMessage response = await PutPlaceAsync(_authorizedHttpClient, meetId, participationId, 7);

        // Assert
        await ShouldBeErrorAsync(response, HttpStatusCode.Conflict, "Meets.PlaceIsAutomatic");
        (await ReadStoredAsync(participationId)).ShouldBe(before);
    }

    [Fact]
    public async Task Delete_ReturnsPlaceIsAutomatic_AndChangesNothing_WhenTheMeetCalculatesPlaces()
    {
        // Arrange
        (int meetId, int participationId) = await AddRankedParticipantAsync();
        StoredPlace before = await ReadStoredAsync(participationId);

        // Act
        HttpResponseMessage response = await DeletePlaceAsync(_authorizedHttpClient, meetId, participationId);

        // Assert
        await ShouldBeErrorAsync(response, HttpStatusCode.Conflict, "Meets.PlaceIsAutomatic");
        (await ReadStoredAsync(participationId)).ShouldBe(before);
    }

    [Fact]
    public async Task Put_ReturnsParticipationNotFound_WhenTheParticipationIsInAnotherMeet()
    {
        // Arrange
        (int otherMeetId, string _) = await CreateMeetAsync(calcPlaces: false);

        // Act
        HttpResponseMessage response = await PutPlaceAsync(_authorizedHttpClient, otherMeetId, _participationId, 1);

        // Assert
        await ShouldBeErrorAsync(response, HttpStatusCode.NotFound, "Meets.ParticipationNotFound");
    }

    [Fact]
    public async Task Delete_ReturnsParticipationNotFound_WhenTheParticipationIsInAnotherMeet()
    {
        // Arrange
        (int otherMeetId, string _) = await CreateMeetAsync(calcPlaces: false);

        // Act
        HttpResponseMessage response = await DeletePlaceAsync(_authorizedHttpClient, otherMeetId, _participationId);

        // Assert
        await ShouldBeErrorAsync(response, HttpStatusCode.NotFound, "Meets.ParticipationNotFound");
    }

    [Fact]
    public async Task Put_ReturnsUnauthorized_WhenNotAuthenticated()
    {
        // Arrange

        // Act
        HttpResponseMessage response = await PutPlaceAsync(_unauthorizedHttpClient, _meetId, _participationId, 1);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Delete_ReturnsUnauthorized_WhenNotAuthenticated()
    {
        // Arrange

        // Act
        HttpResponseMessage response = await DeletePlaceAsync(_unauthorizedHttpClient, _meetId, _participationId);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Put_ReturnsForbidden_WhenNotAdmin()
    {
        // Arrange

        // Act
        HttpResponseMessage response = await PutPlaceAsync(_nonAdminHttpClient, _meetId, _participationId, 1);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Delete_ReturnsForbidden_WhenNotAdmin()
    {
        // Arrange

        // Act
        HttpResponseMessage response = await DeletePlaceAsync(_nonAdminHttpClient, _meetId, _participationId);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Put_ReturnsUnauthorized_WhenTheUserNameClaimIsMissing()
    {
        // Arrange

        // Act
        HttpResponseMessage response = await PutPlaceAsync(_noNameClaimHttpClient, _meetId, _participationId, 1);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Delete_ReturnsUnauthorized_WhenTheUserNameClaimIsMissing()
    {
        // Arrange

        // Act
        HttpResponseMessage response = await DeletePlaceAsync(_noNameClaimHttpClient, _meetId, _participationId);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task TypedPlace_SurvivesSavingAnAttempt()
    {
        // Arrange
        await PutPlaceAsync(_authorizedHttpClient, _meetId, _participationId, 6);

        // Act
        await RecordAttemptAsync(Discipline.Squat, 1, 200.0m, good: true);

        // Assert
        (await ReadStoredAsync()).Place.ShouldBe(6);
    }

    [Fact]
    public async Task TypedPlace_SurvivesDeletingAnAttempt()
    {
        // Arrange
        await RecordAttemptAsync(Discipline.Squat, 1, 200.0m, good: true);
        await RecordAttemptAsync(Discipline.Squat, 2, 210.0m, good: true);
        await PutPlaceAsync(_authorizedHttpClient, _meetId, _participationId, 6);

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.DeleteAsync(
            $"/meets/{_meetId}/participants/{_participationId}/attempts/{(int)Discipline.Squat}/2",
            CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await ReadStoredAsync()).Place.ShouldBe(6);
    }

    [Theory]
    [InlineData(88.0, "open")]
    [InlineData(80.5, "masters1")]
    public async Task TypedPlace_SurvivesCorrectingBodyWeightOrAgeCategory(double bodyWeight, string ageCategorySlug)
    {
        // Arrange
        string athleteSlug = await CreateAthleteAsync(new DateOnly(DateTime.UtcNow.Year - 45, 6, 15));
        int participationId = await AddParticipantAsync(_meetId, athleteSlug);
        await PutPlaceAsync(_authorizedHttpClient, _meetId, participationId, 6);

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.PatchAsJsonAsync(
            $"/meets/{_meetId}/participations/{participationId}",
            new UpdateParticipationCommand((decimal)bodyWeight, ageCategorySlug),
            CancellationToken.None);

        // Assert
        response.IsSuccessStatusCode.ShouldBeTrue();
        (await ReadStoredAsync(participationId)).Place.ShouldBe(6);
    }

    [Fact]
    public async Task TypedPlace_SurvivesEditingTheMeet_WhileCalcPlacesStaysOff()
    {
        // Arrange
        await RecordAttemptAsync(Discipline.Squat, 1, 200.0m, good: true);
        await PutPlaceAsync(_authorizedHttpClient, _meetId, _participationId, 6);

        // Act
        UpdateMeetCommand command = new UpdateMeetCommandBuilder()
            .WithStartDate(DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-1))
            .WithCalcPlaces(false)
            .WithShowTeamPoints(false)
            .Build();
        HttpResponseMessage response = await _authorizedHttpClient.PutAsJsonAsync(
            $"/meets/{_meetSlug}", command, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await ReadStoredAsync()).Place.ShouldBe(6);
    }

    [Fact]
    public async Task TypedPlace_SurvivesABanOnTheAthlete()
    {
        // Arrange
        await RecordAttemptAsync(Discipline.Squat, 1, 200.0m, good: true);
        await PutPlaceAsync(_authorizedHttpClient, _meetId, _participationId, 6);

        // Act
        await BanAthleteAsync();

        // Assert
        (await ReadStoredAsync()).Place.ShouldBe(6);
    }

    private static Task<HttpResponseMessage> PutPlaceAsync(HttpClient client, int meetId, int participationId, int place) =>
        client.PutAsJsonAsync(PlacePath(meetId, participationId), new SetPlaceCommand(place), CancellationToken.None);

    private static Task<HttpResponseMessage> DeletePlaceAsync(HttpClient client, int meetId, int participationId) =>
        client.DeleteAsync(PlacePath(meetId, participationId), CancellationToken.None);

    private static string PlacePath(int meetId, int participationId) =>
        $"/meets/{meetId}/participants/{participationId}/place";

    private static async Task ShouldBeErrorAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        response.StatusCode.ShouldBe(status);
        ErrorResponse? error = await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None);
        error.ShouldNotBeNull();
        error.Code.ShouldBe(code);
    }

    private Task<StoredPlace> ReadStoredAsync() => ReadStoredAsync(_participationId);

    private async Task<StoredPlace> ReadStoredAsync(int participationId)
    {
        List<StoredPlace> rows = await fixture.SqlQueryAsync<StoredPlace>(
            $"SELECT Place, TeamPoints, ModifiedOn, ModifiedBy, Disqualified FROM Participations WHERE ParticipationId = {participationId}");

        return rows.Single();
    }

    private async Task<(int MeetId, int ParticipationId)> AddRankedParticipantAsync()
    {
        (int meetId, string _) = await CreateMeetAsync(calcPlaces: true);
        int participationId = await AddParticipantAsync(meetId, _athleteSlug);

        foreach (Discipline discipline in new[] { Discipline.Squat, Discipline.Bench, Discipline.Deadlift })
        {
            await RecordAttemptAsync(meetId, participationId, discipline, 1, 100.0m, good: true);
        }

        return (meetId, participationId);
    }

    private async Task BanAthleteAsync()
    {
        _bannedAthleteSlugs.Add(_athleteSlug);

        await using AsyncServiceScope scope = fixture.Factory!.Services.CreateAsyncScope();
        ResultsDbContext dbContext = scope.ServiceProvider.GetRequiredService<ResultsDbContext>();

        Athlete athlete = await dbContext.Set<Athlete>()
            .Include(a => a.Bans)
            .SingleAsync(a => a.Slug == _athleteSlug, CancellationToken.None);

        DateTime today = DateTime.UtcNow.Date;
        athlete.AddBan(Ban.Create(athlete.AthleteId, today.AddMonths(-1), today.AddMonths(1)).FromResult());

        await dbContext.SaveChangesAsync(CancellationToken.None);
    }

    private async Task<(int MeetId, string MeetSlug)> CreateMeetAsync(bool calcPlaces)
    {
        CreateMeetCommand command = new CreateMeetCommandBuilder()
            .WithCalcPlaces(calcPlaces)
            .WithShowTeamPoints(calcPlaces)
            .Build();

        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync("/meets", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        string slug = response.Headers.Location!.ToString().TrimStart('/');
        _meetSlugs.Add(slug);

        MeetDetails? details = await _authorizedHttpClient.GetFromJsonAsync<MeetDetails>($"/meets/{slug}", CancellationToken.None);

        return (details!.MeetId, slug);
    }

    private async Task<string> CreateAthleteAsync(DateOnly? dateOfBirth = null)
    {
        CreateAthleteCommandBuilder builder = new CreateAthleteCommandBuilder().WithCountryCode("NOR");

        if (dateOfBirth is DateOnly born)
        {
            builder.WithDateOfBirth(born);
        }

        CreateAthleteCommand command = builder.Build();

        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync("/athletes", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        string slug = Slug.Create($"{command.FirstName} {command.LastName}");
        _athleteSlugs.Add(slug);
        return slug;
    }

    private async Task<int> AddParticipantAsync(int meetId, string athleteSlug)
    {
        AddParticipantCommand command = new AddParticipantCommandBuilder()
            .WithAthleteSlug(athleteSlug)
            .WithBodyWeight(80.5m)
            .WithAgeCategorySlug("open")
            .Build();

        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(
            $"/meets/{meetId}/participants", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        AddParticipantResponse? added = await response.Content.ReadFromJsonAsync<AddParticipantResponse>(CancellationToken.None);
        _participations.Add((meetId, added!.ParticipationId));
        return added.ParticipationId;
    }

    private Task RecordAttemptAsync(Discipline discipline, int round, decimal weight, bool good) =>
        RecordAttemptAsync(_meetId, _participationId, discipline, round, weight, good);

    private async Task RecordAttemptAsync(int meetId, int participationId, Discipline discipline, int round, decimal weight, bool good)
    {
        RecordAttemptCommand command = new RecordAttemptCommandBuilder()
            .WithWeight(weight)
            .WithGood(good)
            .Build();

        HttpResponseMessage response = await _authorizedHttpClient.PutAsJsonAsync(
            $"/meets/{meetId}/participants/{participationId}/attempts/{(int)discipline}/{round}",
            command,
            CancellationToken.None);

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    private sealed record StoredPlace(int Place, int? TeamPoints, DateTime ModifiedOn, string? ModifiedBy, bool Disqualified);
}
