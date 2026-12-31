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

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Athletes;

[Collection(nameof(AthleteResultInputsChangeTestsCollection))]
public sealed class AthleteResultInputsChangeTests(CollectionFixture fixture) : IAsyncLifetime
{
    private static readonly DateOnly MeetDate = new(2025, 3, 15);
    private static readonly DateOnly JuniorDateOfBirth = new(2004, 1, 1);
    private static readonly DateOnly Masters1DateOfBirth = new(1980, 1, 1);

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
        foreach (string slug in _athleteSlugs)
        {
            await fixture.ExecuteSqlAsync(
                $"DELETE FROM Bans WHERE AthleteId = (SELECT AthleteId FROM Athletes WHERE Slug = {slug})");
        }

        foreach ((int meetId, int participationId) in _participations)
        {
            await _authorizedHttpClient.DeleteAsync(
                $"/meets/{meetId}/participants/{participationId}", CancellationToken.None);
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
    public async Task MovesRecordToNewAgeSlot_WhenDateOfBirthChanges()
    {
        // Arrange
        CreateAthleteCommand athlete = await SeedRecordHolderAsync(JuniorDateOfBirth);
        string athleteSlug = SlugOf(athlete);

        (await HoldsRecordAsync(athleteSlug, "junior")).ShouldBeTrue();
        (await HoldsRecordAsync(athleteSlug, "masters1")).ShouldBeFalse();

        // Act
        await UpdateAthleteAsync(athlete, dateOfBirth: Masters1DateOfBirth);

        // Assert
        (await HoldsRecordAsync(athleteSlug, "junior")).ShouldBeFalse();
        (await HoldsRecordAsync(athleteSlug, "masters1")).ShouldBeTrue();
        (await HoldsRecordAsync(athleteSlug, "open")).ShouldBeTrue();
    }

    [Fact]
    public async Task RevokesRecords_WhenCountryChangesFromIceland()
    {
        // Arrange
        CreateAthleteCommand athlete = await SeedRecordHolderAsync(JuniorDateOfBirth);
        string athleteSlug = SlugOf(athlete);

        (await HoldsRecordAsync(athleteSlug, "open")).ShouldBeTrue();

        // Act
        await UpdateAthleteAsync(athlete, countryCode: "NOR");

        // Assert
        (await HoldsRecordAsync(athleteSlug, "open")).ShouldBeFalse();
        (await HoldsRecordAsync(athleteSlug, "junior")).ShouldBeFalse();
    }

    [Fact]
    public async Task RecomputesNothing_WhenNoResultInputChanges()
    {
        // Arrange — a ban inserted without its domain event leaves stored results stale,
        // so any recompute of the athlete would disqualify them and revoke their record
        CreateAthleteCommand athlete = await SeedRecordHolderAsync(JuniorDateOfBirth);
        string athleteSlug = SlugOf(athlete);
        await InsertBanWithoutEventAsync(athleteSlug, MeetDate);

        MeetParticipation before = (await GetParticipationsAsync(_meetSlugs[^1])).Single();
        before.Rank.ShouldBe(1);

        // Act
        await UpdateAthleteAsync(athlete);

        // Assert
        MeetParticipation after = (await GetParticipationsAsync(_meetSlugs[^1])).Single();
        after.Rank.ShouldBe(before.Rank);
        after.Total.ShouldBe(before.Total);
        after.Disqualified.ShouldBeFalse();
        (await HoldsRecordAsync(athleteSlug, "open")).ShouldBeTrue();
    }

    [Fact]
    public async Task MovesRecordToAgeSlotOfKennitala_WhenKennitalaFillsMissingDateOfBirth()
    {
        // Arrange — the date of birth is cleared without its domain event, so the junior record stays
        CreateAthleteCommand athlete = await SeedRecordHolderAsync(JuniorDateOfBirth);
        string athleteSlug = SlugOf(athlete);
        await fixture.ExecuteSqlAsync($"UPDATE Athletes SET DateOfBirth = NULL WHERE Slug = {athleteSlug}");

        (await HoldsRecordAsync(athleteSlug, "junior")).ShouldBeTrue();

        // Act
        await KennitalaTestApi.SaveAsync(_authorizedHttpClient, athleteSlug, KennitalaTestApi.KennitalaFor(Masters1DateOfBirth));
        await _channel.WaitUntilDrainedAsync(TestContext.Current.CancellationToken);

        // Assert
        (await HoldsRecordAsync(athleteSlug, "junior")).ShouldBeFalse();
        (await HoldsRecordAsync(athleteSlug, "masters1")).ShouldBeTrue();
    }

    [Fact]
    public async Task ReturnsKennitalaFromNoOtherAthleteEndpoint()
    {
        // Arrange
        CreateAthleteCommand athlete = await SeedRecordHolderAsync(JuniorDateOfBirth);
        string athleteSlug = SlugOf(athlete);
        string kennitala = KennitalaTestApi.KennitalaFor(JuniorDateOfBirth);
        await KennitalaTestApi.SaveAsync(_authorizedHttpClient, athleteSlug, kennitala);
        string[] paths =
        [
            "/athletes",
            $"/athletes?search={Uri.EscapeDataString(athlete.LastName)}",
            $"/athletes/{athleteSlug}",
            $"/athletes/{athleteSlug}/edit",
            $"/athletes/{athleteSlug}/participations",
            $"/athletes/{athleteSlug}/records",
            $"/meets/{_meetSlugs[^1]}/participations",
            $"/rankings?discipline=total&year={MeetDate.Year}&gender=m&equipmentType=classic&pageSize=500",
        ];

        foreach (string path in paths)
        {
            // Act
            HttpResponseMessage response = await _authorizedHttpClient.GetAsync(path, CancellationToken.None);
            string body = await response.Content.ReadAsStringAsync(CancellationToken.None);

            // Assert
            response.StatusCode.ShouldBe(HttpStatusCode.OK, path);
            body.ShouldNotBe("[]", path);
            body.ShouldNotContain(kennitala[..6], customMessage: path);

            // The random names and slugs in the body can hold any four digits, so only a whole value counts.
            body.ShouldNotContain($"\"{kennitala[6..]}\"", customMessage: path);
        }
    }

    private static string SlugOf(CreateAthleteCommand athlete) =>
        Slug.Create($"{athlete.FirstName} {athlete.LastName}");

    private async Task<CreateAthleteCommand> SeedRecordHolderAsync(DateOnly dateOfBirth)
    {
        int meetId = await CreateMeetAsync();
        CreateAthleteCommand athlete = await CreateAthleteAsync(dateOfBirth);
        int participationId = await AddParticipantAsync(meetId, SlugOf(athlete));

        await RecordAttemptAsync(meetId, participationId, Discipline.Squat, 200.0m);
        await RecordAttemptAsync(meetId, participationId, Discipline.Bench, 130.0m);
        await RecordAttemptAsync(meetId, participationId, Discipline.Deadlift, 250.0m);
        await _channel.WaitUntilDrainedAsync(TestContext.Current.CancellationToken);

        return athlete;
    }

    private async Task<bool> HoldsRecordAsync(string athleteSlug, string ageCategory)
    {
        List<RecordGroup>? groups = await _authorizedHttpClient.GetFromJsonAsync<List<RecordGroup>>(
            $"/records?gender=m&ageCategory={ageCategory}&equipmentType=classic&era=current-era",
            CancellationToken.None);

        groups.ShouldNotBeNull();
        return groups.SelectMany(g => g.Records).Any(r => r.AthleteSlug == athleteSlug);
    }

    private async Task<List<MeetParticipation>> GetParticipationsAsync(string meetSlug)
    {
        List<MeetParticipation>? participations = await _authorizedHttpClient.GetFromJsonAsync<List<MeetParticipation>>(
            $"/meets/{meetSlug}/participations",
            CancellationToken.None);

        participations.ShouldNotBeNull();
        return participations;
    }

    private async Task UpdateAthleteAsync(
        CreateAthleteCommand athlete,
        DateOnly? dateOfBirth = null,
        string? countryCode = null)
    {
        UpdateAthleteCommand command = new UpdateAthleteCommandBuilder()
            .WithFirstName(athlete.FirstName)
            .WithLastName(athlete.LastName)
            .WithGender(athlete.Gender)
            .WithDateOfBirth(dateOfBirth ?? athlete.DateOfBirth)
            .WithCountryCode(countryCode ?? athlete.CountryCode)
            .Build();

        HttpResponseMessage response = await _authorizedHttpClient.PutAsJsonAsync(
            $"/athletes/{SlugOf(athlete)}",
            command,
            CancellationToken.None);

        response.IsSuccessStatusCode.ShouldBeTrue();
        await _channel.WaitUntilDrainedAsync(TestContext.Current.CancellationToken);
    }

    private async Task<int> CreateMeetAsync()
    {
        CreateMeetCommand command = new CreateMeetCommandBuilder()
            .WithStartDate(MeetDate)
            .WithIsRaw(true)
            .WithRecordsPossible(true)
            .Build();

        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(
            "/meets",
            command,
            CancellationToken.None);

        response.EnsureSuccessStatusCode();

        string slug = response.Headers.Location!.ToString().TrimStart('/');
        _meetSlugs.Add(slug);

        MeetDetails? details = await _authorizedHttpClient.GetFromJsonAsync<MeetDetails>(
            $"/meets/{slug}",
            CancellationToken.None);

        return details!.MeetId;
    }

    private async Task<CreateAthleteCommand> CreateAthleteAsync(DateOnly dateOfBirth)
    {
        CreateAthleteCommand command = new CreateAthleteCommandBuilder()
            .WithGender("m")
            .WithDateOfBirth(dateOfBirth)
            .WithCountryCode("ISL")
            .Build();

        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(
            "/athletes",
            command,
            CancellationToken.None);

        response.EnsureSuccessStatusCode();

        _athleteSlugs.Add(SlugOf(command));
        return command;
    }

    private async Task<int> AddParticipantAsync(int meetId, string athleteSlug)
    {
        AddParticipantCommand command = new AddParticipantCommandBuilder()
            .WithAthleteSlug(athleteSlug)
            .WithBodyWeight(80.5m)
            .WithAgeCategorySlug("open")
            .Build();

        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(
            $"/meets/{meetId}/participants",
            command,
            CancellationToken.None);

        response.EnsureSuccessStatusCode();

        AddParticipantResponse? result = await response.Content.ReadFromJsonAsync<AddParticipantResponse>(CancellationToken.None);
        int participationId = result!.ParticipationId;
        _participations.Add((meetId, participationId));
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

    private Task InsertBanWithoutEventAsync(string athleteSlug, DateOnly meetDate)
    {
        DateTime from = meetDate.AddDays(-1).ToDateTime(TimeOnly.MinValue);
        DateTime to = meetDate.AddDays(1).ToDateTime(TimeOnly.MinValue);

        return fixture.ExecuteSqlAsync(
            $"INSERT INTO Bans (AthleteId, FromDate, ToDate) SELECT AthleteId, {from}, {to} FROM Athletes WHERE Slug = {athleteSlug}");
    }
}
