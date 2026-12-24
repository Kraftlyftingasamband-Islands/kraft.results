using System.Globalization;
using System.Net;
using System.Net.Http.Json;

using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Contracts.Clubs;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.WebApi.IntegrationTests.Builders;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.ValueObjects;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Meets;

[Collection(nameof(MeetsCollection))]
public sealed class UpdateParticipationTests(CollectionFixture fixture) : IAsyncLifetime
{
    private static readonly DateOnly SubJuniorDateOfBirth = DateOnly.FromDateTime(DateTime.Today.AddYears(-14));
    private static readonly DateOnly OpenDateOfBirth = new(1990, 1, 1);

    private readonly HttpClient _authorizedHttpClient = fixture.CreateAuthorizedHttpClient();
    private readonly List<string> _athleteSlugs = [];
    private readonly List<string> _meetSlugs = [];
    private readonly List<string> _clubSlugs = [];
    private readonly List<(int MeetId, int ParticipationId)> _participations = [];

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public async ValueTask DisposeAsync()
    {
        foreach ((int meetId, int participationId) in Enumerable.Reverse(_participations))
        {
            await _authorizedHttpClient.DeleteAsync($"/meets/{meetId}/participants/{participationId}", CancellationToken.None);
        }

        foreach (string meetSlug in _meetSlugs)
        {
            await _authorizedHttpClient.DeleteAsync($"/meets/{meetSlug}", CancellationToken.None);
        }

        foreach (string slug in _athleteSlugs)
        {
            await _authorizedHttpClient.DeleteAsync($"/athletes/{slug}", CancellationToken.None);
        }

        foreach (string slug in _clubSlugs)
        {
            await _authorizedHttpClient.DeleteAsync($"/teams/{slug}", CancellationToken.None);
        }

        _authorizedHttpClient.Dispose();
    }

    [Fact]
    public async Task SavesBodyWeightAndAgeCategory_InOneRequest()
    {
        // Arrange
        (int meetId, string _, CreateMeetCommand _) = await CreateMeetAsync();
        int participationId = await AddParticipantAsync(meetId, SubJuniorDateOfBirth, "open", 80.5m, clubId: null);

        // Act
        HttpResponseMessage response = await PatchAsync(meetId, participationId, new UpdateParticipationCommand(70m, "junior"));

        // Assert — the 74 kg class is juniors-only, so it shows the junior age category was saved
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        MeetParticipation participation = await GetParticipationAsync(meetId, participationId);
        participation.BodyWeight.ShouldBe(70m);
        participation.WeightCategory.ShouldBe("74");
    }

    [Fact]
    public async Task KeepsStoredClub_WhenAnOldClientSendsAnotherClub()
    {
        // Arrange
        (int meetId, string _, CreateMeetCommand _) = await CreateMeetAsync();
        int clubId = await CreateClubAsync();
        int otherClubId = await CreateClubAsync();
        int participationId = await AddParticipantAsync(meetId, OpenDateOfBirth, "open", 80.5m, clubId);

        // Act
        HttpResponseMessage response = await PatchRawAsync(meetId, participationId, new { BodyWeight = 81m, ClubId = otherClubId });

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        MeetParticipation participation = await GetParticipationAsync(meetId, participationId);
        participation.BodyWeight.ShouldBe(81m);
        participation.ClubId.ShouldBe(clubId);
    }

    [Fact]
    public async Task KeepsStoredAgeCategory_WhenSlugIsAbsent()
    {
        // Arrange
        (int meetId, string _, CreateMeetCommand _) = await CreateMeetAsync();
        int participationId = await AddParticipantAsync(meetId, SubJuniorDateOfBirth, "junior", 70m, clubId: null);

        // Act
        HttpResponseMessage response = await PatchAsync(meetId, participationId, new UpdateParticipationCommand(71m, null));

        // Assert — the 74 kg class is juniors-only, so the lifter is still a junior
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await GetParticipationAsync(meetId, participationId)).WeightCategory.ShouldBe("74");
    }

    [Fact]
    public async Task KeepsStoredClub_AtNationalMeet()
    {
        // Arrange
        (int meetId, string _, CreateMeetCommand _) = await CreateMeetAsync();
        int clubId = await CreateClubAsync();
        int participationId = await AddParticipantAsync(meetId, OpenDateOfBirth, "open", 80.5m, clubId);

        // Act
        HttpResponseMessage response = await PatchAsync(meetId, participationId, new UpdateParticipationCommand(82m, null));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await GetParticipationAsync(meetId, participationId)).ClubId.ShouldBe(clubId);
    }

    [Fact]
    public async Task ReturnsBadRequestAndChangesNothing_WhenAgeCategoryIsNotEligible()
    {
        // Arrange
        (int meetId, string _, CreateMeetCommand _) = await CreateMeetAsync();
        int participationId = await AddParticipantAsync(meetId, OpenDateOfBirth, "open", 80.5m, clubId: null);

        // Act
        HttpResponseMessage response = await PatchAsync(meetId, participationId, new UpdateParticipationCommand(90m, "junior"));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync(CancellationToken.None)).ShouldContain("Meets.AgeCategoryNotEligible");
        MeetParticipation participation = await GetParticipationAsync(meetId, participationId);
        participation.BodyWeight.ShouldBe(80.5m);
        participation.AgeCategorySlug.ShouldBe("open");
    }

    [Fact]
    public async Task AcceptsStoredAgeCategory_WhenLifterIsNoLongerEligible()
    {
        // Arrange
        (int meetId, string _, CreateMeetCommand _) = await CreateMeetAsync();
        (int participationId, string athleteSlug, CreateAthleteCommand athlete) =
            await AddParticipantWithAthleteAsync(meetId, SubJuniorDateOfBirth, "junior", 70m, clubId: null);
        await MakeAthleteOpenAgeAsync(athleteSlug, athlete);

        // Act
        HttpResponseMessage response = await PatchAsync(meetId, participationId, new UpdateParticipationCommand(71m, "junior"));

        // Assert — the 74 kg class is juniors-only, so the lifter is still a junior
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        MeetParticipation participation = await GetParticipationAsync(meetId, participationId);
        participation.BodyWeight.ShouldBe(71m);
        participation.WeightCategory.ShouldBe("74");
    }

    [Fact]
    public async Task ReturnsNotFound_WhenAgeCategoryIsUnknown()
    {
        // Arrange
        (int meetId, string _, CreateMeetCommand _) = await CreateMeetAsync();
        int participationId = await AddParticipantAsync(meetId, OpenDateOfBirth, "open", 80.5m, clubId: null);

        // Act
        HttpResponseMessage response = await PatchAsync(meetId, participationId, new UpdateParticipationCommand(80.5m, "no-such-category"));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await response.Content.ReadAsStringAsync(CancellationToken.None)).ShouldContain("Meets.AgeCategoryNotFound");
    }

    [Fact]
    public async Task IgnoresClub_WhenAnOldClientSendsAnUnknownClub()
    {
        // Arrange
        (int meetId, string _, CreateMeetCommand _) = await CreateMeetAsync();
        int clubId = await CreateClubAsync();
        int participationId = await AddParticipantAsync(meetId, OpenDateOfBirth, "open", 80.5m, clubId);

        // Act
        HttpResponseMessage response = await PatchRawAsync(meetId, participationId, new { BodyWeight = 90m, ClubId = int.MaxValue });

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        MeetParticipation participation = await GetParticipationAsync(meetId, participationId);
        participation.BodyWeight.ShouldBe(90m);
        participation.ClubId.ShouldBe(clubId);
    }

    [Fact]
    public async Task KeepsStoredClub_WhenAnOldClientSendsANewClubAtInternationalMeet()
    {
        // Arrange
        (int meetId, string _, CreateMeetCommand _) = await CreateMeetAsync(international: true);
        int clubId = await CreateClubAsync();
        int otherClubId = await CreateClubAsync();
        int participationId = await AddParticipantAsync(meetId, OpenDateOfBirth, "open", 80.5m, clubId);

        // Act
        HttpResponseMessage response = await PatchRawAsync(meetId, participationId, new { BodyWeight = 90m, ClubId = otherClubId });

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        MeetParticipation participation = await GetParticipationAsync(meetId, participationId);
        participation.BodyWeight.ShouldBe(90m);
        participation.ClubId.ShouldBe(clubId);
    }

    [Fact]
    public async Task KeepsStoredClub_AtInternationalMeet()
    {
        // Arrange
        (int meetId, int participationId, int clubId) = await AddClubLifterToMeetMadeInternationalAsync();

        // Act
        HttpResponseMessage response = await PatchAsync(meetId, participationId, new UpdateParticipationCommand(81m, null));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        MeetParticipation participation = await GetParticipationAsync(meetId, participationId);
        participation.BodyWeight.ShouldBe(81m);
        participation.ClubId.ShouldBe(clubId);
    }

    [Fact]
    public async Task AcceptsStoredClubFromAnOldClient_AtInternationalMeet()
    {
        // Arrange
        (int meetId, int participationId, int clubId) = await AddClubLifterToMeetMadeInternationalAsync();

        // Act
        HttpResponseMessage response = await PatchRawAsync(meetId, participationId, new { BodyWeight = 81m, ClubId = clubId });

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await GetParticipationAsync(meetId, participationId)).ClubId.ShouldBe(clubId);
    }

    [Fact]
    public async Task ReturnsEligibleAgeCategorySlugs_ForParticipation()
    {
        // Arrange
        (int meetId, string meetSlug, CreateMeetCommand _) = await CreateMeetAsync();
        int participationId = await AddParticipantAsync(meetId, SubJuniorDateOfBirth, "subjunior", 80.5m, clubId: null);

        // Act
        MeetParticipation single = await GetParticipationAsync(meetId, participationId);
        List<MeetParticipation>? all = await _authorizedHttpClient.GetFromJsonAsync<List<MeetParticipation>>(
            $"/meets/{meetSlug}/participations", CancellationToken.None);

        // Assert
        single.EligibleAgeCategorySlugs.ShouldBe(["subjunior", "junior", "open"]);
        all!.Single(p => p.ParticipationId == participationId).EligibleAgeCategorySlugs.ShouldBe(["subjunior", "junior", "open"]);
    }

    [Fact]
    public async Task ReturnsClubId_ForParticipation()
    {
        // Arrange
        (int meetId, string meetSlug, CreateMeetCommand _) = await CreateMeetAsync();
        int clubId = await CreateClubAsync();
        int participationId = await AddParticipantAsync(meetId, OpenDateOfBirth, "open", 80.5m, clubId);

        // Act
        MeetParticipation single = await GetParticipationAsync(meetId, participationId);
        List<MeetParticipation>? all = await _authorizedHttpClient.GetFromJsonAsync<List<MeetParticipation>>(
            $"/meets/{meetSlug}/participations", CancellationToken.None);

        // Assert
        single.ClubId.ShouldBe(clubId);
        all!.Single(p => p.ParticipationId == participationId).ClubId.ShouldBe(clubId);
    }

    private async Task<HttpResponseMessage> PatchAsync(int meetId, int participationId, UpdateParticipationCommand command) =>
        await _authorizedHttpClient.PatchAsJsonAsync(
            $"/meets/{meetId}/participations/{participationId}", command, CancellationToken.None);

    private async Task<HttpResponseMessage> PatchRawAsync(int meetId, int participationId, object body) =>
        await _authorizedHttpClient.PatchAsJsonAsync(
            $"/meets/{meetId}/participations/{participationId}", body, CancellationToken.None);

    private async Task<MeetParticipation> GetParticipationAsync(int meetId, int participationId)
    {
        MeetParticipation? participation = await _authorizedHttpClient.GetFromJsonAsync<MeetParticipation>(
            $"/meets/{meetId}/participations/{participationId}", CancellationToken.None);

        participation.ShouldNotBeNull();
        return participation;
    }

    private async Task<(int MeetId, int ParticipationId, int ClubId)> AddClubLifterToMeetMadeInternationalAsync()
    {
        (int meetId, string meetSlug, CreateMeetCommand meet) = await CreateMeetAsync();
        int clubId = await CreateClubAsync();
        int participationId = await AddParticipantAsync(meetId, OpenDateOfBirth, "open", 80.5m, clubId);

        UpdateMeetCommand update = new UpdateMeetCommandBuilder()
            .WithTitle(meet.Title)
            .WithStartDate(meet.StartDate)
            .WithShowTeamPoints(false)
            .WithIsInternational(true)
            .Build();

        HttpResponseMessage response = await _authorizedHttpClient.PutAsJsonAsync($"/meets/{meetSlug}", update, CancellationToken.None);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        return (meetId, participationId, clubId);
    }

    private async Task<(int MeetId, string MeetSlug, CreateMeetCommand Command)> CreateMeetAsync(bool international = false)
    {
        CreateMeetCommand command = new CreateMeetCommandBuilder()
            .WithIsInternational(international)
            .WithShowTeamPoints(!international)
            .Build();

        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync("/meets", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        string slug = response.Headers.Location!.ToString().TrimStart('/');
        _meetSlugs.Add(slug);

        MeetDetails? details = await _authorizedHttpClient.GetFromJsonAsync<MeetDetails>($"/meets/{slug}", CancellationToken.None);
        return (details!.MeetId, slug, command);
    }

    private async Task<int> CreateClubAsync()
    {
        CreateClubCommand command = new CreateClubCommandBuilder().Build();

        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync("/teams", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();
        _clubSlugs.Add(Slug.Create(command.Title));

        string location = response.Headers.Location!.ToString().TrimStart('/');
        return int.Parse(location, CultureInfo.InvariantCulture);
    }

    private async Task<int> AddParticipantAsync(int meetId, DateOnly dateOfBirth, string ageCategorySlug, decimal bodyWeight, int? clubId) =>
        (await AddParticipantWithAthleteAsync(meetId, dateOfBirth, ageCategorySlug, bodyWeight, clubId)).ParticipationId;

    private async Task<(int ParticipationId, string AthleteSlug, CreateAthleteCommand Athlete)> AddParticipantWithAthleteAsync(
        int meetId, DateOnly dateOfBirth, string ageCategorySlug, decimal bodyWeight, int? clubId)
    {
        CreateAthleteCommand athleteCommand = new CreateAthleteCommandBuilder()
            .WithCountryCode("NOR")
            .WithDateOfBirth(dateOfBirth)
            .Build();
        HttpResponseMessage athleteResponse = await _authorizedHttpClient.PostAsJsonAsync("/athletes", athleteCommand, CancellationToken.None);
        athleteResponse.EnsureSuccessStatusCode();

        string athleteSlug = Slug.Create($"{athleteCommand.FirstName} {athleteCommand.LastName}");
        _athleteSlugs.Add(athleteSlug);

        await ClubHistorySeeding.GiveClubAtMeetAsync(fixture, _authorizedHttpClient, athleteSlug, clubId, meetId);

        AddParticipantCommand command = new AddParticipantCommandBuilder()
            .WithAthleteSlug(athleteSlug)
            .WithBodyWeight(bodyWeight)
            .WithAgeCategorySlug(ageCategorySlug)
            .Build();

        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(
            $"/meets/{meetId}/participants", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        AddParticipantResponse? result = await response.Content.ReadFromJsonAsync<AddParticipantResponse>(CancellationToken.None);
        _participations.Add((meetId, result!.ParticipationId));

        return (result.ParticipationId, athleteSlug, athleteCommand);
    }

    private async Task MakeAthleteOpenAgeAsync(string athleteSlug, CreateAthleteCommand athlete)
    {
        UpdateAthleteCommand update = new UpdateAthleteCommandBuilder()
            .WithFirstName(athlete.FirstName)
            .WithLastName(athlete.LastName)
            .WithGender(athlete.Gender)
            .WithCountryCode(athlete.CountryCode)
            .WithDateOfBirth(OpenDateOfBirth)
            .Build();

        HttpResponseMessage response = await _authorizedHttpClient.PutAsJsonAsync($"/athletes/{athleteSlug}", update, CancellationToken.None);
        response.IsSuccessStatusCode.ShouldBeTrue();
    }
}
