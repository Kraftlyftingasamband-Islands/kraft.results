using System.Net;
using System.Net.Http.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Records;
using KRAFT.Results.WebApi.Enums;
using KRAFT.Results.WebApi.Features.Records.ComputeRecords;
using KRAFT.Results.WebApi.IntegrationTests.Builders;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.ValueObjects;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Meets;

[Collection(nameof(MeetResultInputsChangeTestsCollection))]
public sealed class MeetResultInputsChangeTests(CollectionFixture fixture) : IAsyncLifetime
{
    private const int PowerliftingMeetTypeId = 1;
    private const int BenchpressMeetTypeId = 2;
    private const string CurrentEra = "current-era";
    private const string HistoricalEra = "historical-era";

    private static readonly DateOnly CurrentEraDate = new(2025, 3, 15);
    private static readonly DateOnly LaterCurrentEraDate = new(2025, 4, 12);
    private static readonly DateOnly HistoricalEraDate = new(2015, 3, 15);
    private static readonly DateOnly OpenDateOfBirth = new(1995, 1, 1);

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
    public async Task RanksBombedOutBenchers_WhenCategoryChangesFromPowerliftingToBenchpress()
    {
        // Arrange
        MeetOptions meet = new(CurrentEraDate, PowerliftingMeetTypeId, IsRaw: true, RecordsPossible: true);
        (int meetId, string meetSlug) = await CreateMeetAsync(meet);

        int strongerId = await AddParticipantAsync(meetId, await CreateAthleteAsync(OpenDateOfBirth));
        await RecordAttemptAsync(meetId, strongerId, Discipline.Squat, 1, 200.0m, good: false);
        await RecordAttemptAsync(meetId, strongerId, Discipline.Bench, 1, 150.0m, good: true);

        int weakerId = await AddParticipantAsync(meetId, await CreateAthleteAsync(OpenDateOfBirth));
        await RecordAttemptAsync(meetId, weakerId, Discipline.Bench, 1, 120.0m, good: true);
        await _channel.WaitUntilDrainedAsync(TestContext.Current.CancellationToken);

        List<MeetParticipation> before = await GetParticipationsAsync(meetSlug);
        before.ShouldAllBe(p => p.Disqualified && p.Rank == 0 && p.Total == 0);

        // Act
        await UpdateMeetAsync(meetSlug, meet with { MeetTypeId = BenchpressMeetTypeId });

        // Assert
        List<MeetParticipation> after = await GetParticipationsAsync(meetSlug);
        MeetParticipation stronger = after.Single(p => p.ParticipationId == strongerId);
        MeetParticipation weaker = after.Single(p => p.ParticipationId == weakerId);

        stronger.Disqualified.ShouldBeFalse();
        stronger.Total.ShouldBe(150.0m);
        stronger.Rank.ShouldBe(1);
        weaker.Disqualified.ShouldBeFalse();
        weaker.Total.ShouldBe(120.0m);
        weaker.Rank.ShouldBe(2);
    }

    [Fact]
    public async Task MovesRecordsToOtherEra_WhenStartDateCrossesEraBoundary()
    {
        // Arrange
        MeetOptions meet = new(CurrentEraDate, PowerliftingMeetTypeId, IsRaw: true, RecordsPossible: true);
        string athleteSlug = await SeedRecordHolderAsync(meet);

        (await HoldsOpenRecordAsync(athleteSlug, "classic", CurrentEra)).ShouldBeTrue();
        (await HoldsOpenRecordAsync(athleteSlug, "classic", HistoricalEra)).ShouldBeFalse();

        // Act
        await UpdateMeetAsync(_meetSlugs[^1], meet with { StartDate = HistoricalEraDate });

        // Assert
        (await HoldsOpenRecordAsync(athleteSlug, "classic", CurrentEra)).ShouldBeFalse();
        (await HoldsOpenRecordAsync(athleteSlug, "classic", HistoricalEra)).ShouldBeTrue();
    }

    [Fact]
    public async Task MovesRecordsToClassic_WhenIsRawTurnsOn()
    {
        // Arrange
        MeetOptions meet = new(CurrentEraDate, PowerliftingMeetTypeId, IsRaw: false, RecordsPossible: true);
        string athleteSlug = await SeedRecordHolderAsync(meet);

        (await HoldsOpenRecordAsync(athleteSlug, "equipped", CurrentEra)).ShouldBeTrue();
        (await HoldsOpenRecordAsync(athleteSlug, "classic", CurrentEra)).ShouldBeFalse();

        // Act
        await UpdateMeetAsync(_meetSlugs[^1], meet with { IsRaw = true });

        // Assert
        (await HoldsOpenRecordAsync(athleteSlug, "equipped", CurrentEra)).ShouldBeFalse();
        (await HoldsOpenRecordAsync(athleteSlug, "classic", CurrentEra)).ShouldBeTrue();
    }

    [Fact]
    public async Task RevokesRecords_WhenRecordsPossibleTurnsOff()
    {
        // Arrange
        MeetOptions meet = new(CurrentEraDate, PowerliftingMeetTypeId, IsRaw: true, RecordsPossible: true);
        string athleteSlug = await SeedRecordHolderAsync(meet);

        (await HoldsOpenRecordAsync(athleteSlug, "classic", CurrentEra)).ShouldBeTrue();

        // Act
        await UpdateMeetAsync(_meetSlugs[^1], meet with { RecordsPossible = false });

        // Assert
        (await HoldsOpenRecordAsync(athleteSlug, "classic", CurrentEra)).ShouldBeFalse();
    }

    [Fact]
    public async Task BuildsRecords_WhenRecordsPossibleTurnsOn()
    {
        // Arrange
        MeetOptions meet = new(CurrentEraDate, PowerliftingMeetTypeId, IsRaw: true, RecordsPossible: false);
        string athleteSlug = await SeedRecordHolderAsync(meet);

        (await HoldsOpenRecordAsync(athleteSlug, "classic", CurrentEra)).ShouldBeFalse();

        // Act
        await UpdateMeetAsync(_meetSlugs[^1], meet with { RecordsPossible = true });

        // Assert
        (await HoldsOpenRecordAsync(athleteSlug, "classic", CurrentEra)).ShouldBeTrue();
    }

    [Fact]
    public async Task SetsNoRecordsAndLeavesCurrentOnes_WhenMeetIsUnpublished()
    {
        // Arrange
        MeetOptions published = new(CurrentEraDate, PowerliftingMeetTypeId, IsRaw: true, RecordsPossible: true);
        string previousHolderSlug = await SeedRecordHolderAsync(published);
        List<string> previousCategories = await HeldOpenRecordCategoriesAsync(previousHolderSlug, "classic", CurrentEra);
        previousCategories.ShouldContain(RecordCategory.Squat.ToDisplayName());
        previousCategories.ShouldContain(RecordCategory.Total.ToDisplayName());

        // Act
        string unpublishedLifterSlug = await SeedRecordHolderAsync(
            published with { StartDate = LaterCurrentEraDate, PublishedResults = false },
            extra: 10.0m);

        // Assert
        (await HeldOpenRecordCategoriesAsync(unpublishedLifterSlug, "classic", CurrentEra)).ShouldBeEmpty();
        (await HeldOpenRecordCategoriesAsync(previousHolderSlug, "classic", CurrentEra))
            .ShouldBe(previousCategories, ignoreOrder: true);
    }

    [Fact]
    public async Task SetsLiftAndTotalRecords_WhenMeetIsPublished()
    {
        // Arrange
        MeetOptions published = new(CurrentEraDate, PowerliftingMeetTypeId, IsRaw: true, RecordsPossible: true);
        string previousHolderSlug = await SeedRecordHolderAsync(published);
        List<string> previousCategories = await HeldOpenRecordCategoriesAsync(previousHolderSlug, "classic", CurrentEra);
        previousCategories.ShouldContain(RecordCategory.Squat.ToDisplayName());
        previousCategories.ShouldContain(RecordCategory.Total.ToDisplayName());

        MeetOptions unpublished = published with { StartDate = LaterCurrentEraDate, PublishedResults = false };
        string lifterSlug = await SeedRecordHolderAsync(unpublished, extra: 10.0m);

        // Act
        await UpdateMeetAsync(_meetSlugs[^1], unpublished with { PublishedResults = true });

        // Assert
        (await HeldOpenRecordCategoriesAsync(lifterSlug, "classic", CurrentEra))
            .ShouldBe(previousCategories, ignoreOrder: true);
        (await HeldOpenRecordCategoriesAsync(previousHolderSlug, "classic", CurrentEra)).ShouldBeEmpty();
    }

    [Fact]
    public async Task RestoresPreviousRecords_WhenMeetIsUnpublished()
    {
        // Arrange
        MeetOptions published = new(CurrentEraDate, PowerliftingMeetTypeId, IsRaw: true, RecordsPossible: true);
        string previousHolderSlug = await SeedRecordHolderAsync(published);
        List<string> previousCategories = await HeldOpenRecordCategoriesAsync(previousHolderSlug, "classic", CurrentEra);
        previousCategories.ShouldContain(RecordCategory.Squat.ToDisplayName());
        previousCategories.ShouldContain(RecordCategory.Total.ToDisplayName());

        MeetOptions later = published with { StartDate = LaterCurrentEraDate };
        string lifterSlug = await SeedRecordHolderAsync(later, extra: 10.0m);
        (await HeldOpenRecordCategoriesAsync(previousHolderSlug, "classic", CurrentEra)).ShouldBeEmpty();

        // Act
        await UpdateMeetAsync(_meetSlugs[^1], later with { PublishedResults = false });

        // Assert
        (await HeldOpenRecordCategoriesAsync(lifterSlug, "classic", CurrentEra)).ShouldBeEmpty();
        (await HeldOpenRecordCategoriesAsync(previousHolderSlug, "classic", CurrentEra))
            .ShouldBe(previousCategories, ignoreOrder: true);
    }

    [Fact]
    public async Task RecomputesNothing_WhenNoResultInputChanges()
    {
        // Arrange — a ban inserted without its domain event leaves stored results stale,
        // so any recompute of the meet would disqualify the lifter and revoke their record
        MeetOptions meet = new(CurrentEraDate, PowerliftingMeetTypeId, IsRaw: true, RecordsPossible: true);
        string athleteSlug = await SeedRecordHolderAsync(meet);
        string meetSlug = _meetSlugs[^1];
        await InsertBanWithoutEventAsync(athleteSlug, CurrentEraDate);

        MeetParticipation before = (await GetParticipationsAsync(meetSlug)).Single();
        before.Rank.ShouldBe(1);

        // Act
        await UpdateMeetAsync(
            meetSlug,
            meet,
            title: "Renamed meet",
            text: "New text",
            location: "Reykjavík");

        // Assert
        MeetParticipation after = (await GetParticipationsAsync(meetSlug)).Single();
        after.Rank.ShouldBe(before.Rank);
        after.Total.ShouldBe(before.Total);
        after.Disqualified.ShouldBeFalse();
        (await HoldsOpenRecordAsync(athleteSlug, "classic", CurrentEra)).ShouldBeTrue();
    }

    private async Task<string> SeedRecordHolderAsync(MeetOptions meet, decimal extra = 0.0m)
    {
        (int meetId, string _) = await CreateMeetAsync(meet);
        string athleteSlug = await CreateAthleteAsync(OpenDateOfBirth);
        int participationId = await AddParticipantAsync(meetId, athleteSlug);

        await RecordAttemptAsync(meetId, participationId, Discipline.Squat, 1, 200.0m + extra, good: true);
        await RecordAttemptAsync(meetId, participationId, Discipline.Bench, 1, 130.0m + extra, good: true);
        await RecordAttemptAsync(meetId, participationId, Discipline.Deadlift, 1, 250.0m + extra, good: true);
        await _channel.WaitUntilDrainedAsync(TestContext.Current.CancellationToken);

        return athleteSlug;
    }

    private async Task<List<string>> HeldOpenRecordCategoriesAsync(string athleteSlug, string equipmentType, string era)
    {
        List<RecordGroup>? groups = await _authorizedHttpClient.GetFromJsonAsync<List<RecordGroup>>(
            $"/records?gender=m&ageCategory=open&equipmentType={equipmentType}&era={era}",
            CancellationToken.None);

        groups.ShouldNotBeNull();
        return groups
            .Where(g => g.Records.Any(r => r.AthleteSlug == athleteSlug))
            .Select(g => g.Category)
            .ToList();
    }

    private async Task<bool> HoldsOpenRecordAsync(string athleteSlug, string equipmentType, string era)
    {
        List<RecordGroup>? groups = await _authorizedHttpClient.GetFromJsonAsync<List<RecordGroup>>(
            $"/records?gender=m&ageCategory=open&equipmentType={equipmentType}&era={era}",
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

    private async Task UpdateMeetAsync(
        string meetSlug,
        MeetOptions meet,
        string title = "Meet result inputs",
        string? text = null,
        string? location = null)
    {
        UpdateMeetCommand command = new UpdateMeetCommandBuilder()
            .WithTitle(title)
            .WithStartDate(meet.StartDate)
            .WithMeetTypeId(meet.MeetTypeId)
            .WithIsRaw(meet.IsRaw)
            .WithRecordsPossible(meet.RecordsPossible)
            .WithPublishedResults(meet.PublishedResults)
            .WithText(text)
            .WithLocation(location)
            .Build();

        HttpResponseMessage response = await _authorizedHttpClient.PutAsJsonAsync(
            $"/meets/{meetSlug}",
            command,
            CancellationToken.None);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        await _channel.WaitUntilDrainedAsync(TestContext.Current.CancellationToken);
    }

    private async Task<(int MeetId, string MeetSlug)> CreateMeetAsync(MeetOptions meet)
    {
        CreateMeetCommand command = new CreateMeetCommandBuilder()
            .WithTitle("Meet result inputs")
            .WithStartDate(meet.StartDate)
            .WithMeetTypeId(meet.MeetTypeId)
            .WithIsRaw(meet.IsRaw)
            .WithRecordsPossible(meet.RecordsPossible)
            .WithPublishedResults(meet.PublishedResults)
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

        return (details!.MeetId, slug);
    }

    private async Task<string> CreateAthleteAsync(DateOnly dateOfBirth)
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
            $"/meets/{meetId}/participants",
            command,
            CancellationToken.None);

        response.EnsureSuccessStatusCode();

        AddParticipantResponse? result = await response.Content.ReadFromJsonAsync<AddParticipantResponse>(CancellationToken.None);
        int participationId = result!.ParticipationId;
        _participations.Add((meetId, participationId));
        return participationId;
    }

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

    private Task InsertBanWithoutEventAsync(string athleteSlug, DateOnly meetDate)
    {
        DateTime from = meetDate.AddDays(-1).ToDateTime(TimeOnly.MinValue);
        DateTime to = meetDate.AddDays(1).ToDateTime(TimeOnly.MinValue);

        return fixture.ExecuteSqlAsync(
            $"INSERT INTO Bans (AthleteId, FromDate, ToDate) SELECT AthleteId, {from}, {to} FROM Athletes WHERE Slug = {athleteSlug}");
    }

    private sealed record class MeetOptions(
        DateOnly StartDate,
        int MeetTypeId,
        bool IsRaw,
        bool RecordsPossible,
        bool PublishedResults = true);
}
