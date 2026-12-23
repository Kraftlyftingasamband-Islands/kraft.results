using System.Net;
using System.Net.Http.Json;

using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.WebApi.IntegrationTests.Builders;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.ValueObjects;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Meets;

[Collection(nameof(MeetsCollection))]
public sealed class GetParticipationWeightCategoryTests(CollectionFixture fixture) : IAsyncLifetime
{
    private readonly HttpClient _authorizedHttpClient = fixture.CreateAuthorizedHttpClient();
    private readonly HttpClient _nonAdminHttpClient = fixture.CreateNonAdminAuthorizedHttpClient();
    private int _meetId;
    private string _meetSlug = string.Empty;
    private string _athleteSlug = string.Empty;
    private int _participationId;

    public async ValueTask InitializeAsync()
    {
        CreateMeetCommand meetCommand = new CreateMeetCommandBuilder().Build();
        HttpResponseMessage createResponse = await _authorizedHttpClient.PostAsJsonAsync("/meets", meetCommand, CancellationToken.None);
        createResponse.EnsureSuccessStatusCode();
        _meetSlug = createResponse.Headers.Location!.ToString().TrimStart('/');

        MeetDetails? details = await _authorizedHttpClient.GetFromJsonAsync<MeetDetails>($"/meets/{_meetSlug}", CancellationToken.None);
        _meetId = details!.MeetId;

        CreateAthleteCommand athleteCommand = new CreateAthleteCommandBuilder().WithCountryCode("NOR").Build();
        HttpResponseMessage athleteResponse = await _authorizedHttpClient.PostAsJsonAsync("/athletes", athleteCommand, CancellationToken.None);
        athleteResponse.EnsureSuccessStatusCode();
        _athleteSlug = Slug.Create($"{athleteCommand.FirstName} {athleteCommand.LastName}");

        AddParticipantCommand participantCommand = new AddParticipantCommandBuilder()
            .WithAthleteSlug(_athleteSlug)
            .WithBodyWeight(70m)
            .WithAgeCategorySlug("open")
            .Build();
        HttpResponseMessage participantResponse = await _authorizedHttpClient.PostAsJsonAsync(
            $"/meets/{_meetId}/participants", participantCommand, CancellationToken.None);
        participantResponse.EnsureSuccessStatusCode();

        AddParticipantResponse? result = await participantResponse.Content.ReadFromJsonAsync<AddParticipantResponse>(CancellationToken.None);
        _participationId = result!.ParticipationId;
    }

    public async ValueTask DisposeAsync()
    {
        await _authorizedHttpClient.DeleteAsync($"/meets/{_meetId}/participants/{_participationId}", CancellationToken.None);
        await _authorizedHttpClient.DeleteAsync($"/meets/{_meetSlug}", CancellationToken.None);
        await _authorizedHttpClient.DeleteAsync($"/athletes/{_athleteSlug}", CancellationToken.None);
        _authorizedHttpClient.Dispose();
        _nonAdminHttpClient.Dispose();
    }

    [Fact]
    public async Task ReturnsClassForBodyWeight()
    {
        // Act
        HttpResponseMessage response = await _authorizedHttpClient.GetAsync(Path("bodyWeight=90"), CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        ParticipationWeightCategory? result = await response.Content.ReadFromJsonAsync<ParticipationWeightCategory>(CancellationToken.None);
        result!.WeightCategory.ShouldBe("93");
    }

    [Fact]
    public async Task ReturnsJuniorsOnlyClass_ForJuniorAgeCategory()
    {
        // Act
        ParticipationWeightCategory? result = await _authorizedHttpClient.GetFromJsonAsync<ParticipationWeightCategory>(
            Path("bodyWeight=70&ageCategorySlug=junior"), CancellationToken.None);

        // Assert
        result!.WeightCategory.ShouldBe("74");
    }

    [Fact]
    public async Task ChangesNothing()
    {
        // Act
        await _authorizedHttpClient.GetAsync(Path("bodyWeight=90&ageCategorySlug=junior"), CancellationToken.None);

        // Assert
        MeetParticipation? participation = await _authorizedHttpClient.GetFromJsonAsync<MeetParticipation>(
            $"/meets/{_meetId}/participations/{_participationId}", CancellationToken.None);
        participation!.BodyWeight.ShouldBe(70m);
        participation.AgeCategorySlug.ShouldBe("open");
        participation.WeightCategory.ShouldBe("83");
    }

    [Fact]
    public async Task ReturnsBadRequest_WhenNoClassFits()
    {
        // Act
        HttpResponseMessage response = await _authorizedHttpClient.GetAsync(Path("bodyWeight=399"), CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync(CancellationToken.None)).ShouldContain("Meets.NoMatchingWeightCategory");
    }

    [Fact]
    public async Task ReturnsBadRequest_WhenBodyWeightIsInvalid()
    {
        // Act
        HttpResponseMessage response = await _authorizedHttpClient.GetAsync(Path("bodyWeight=0"), CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task ReturnsNotFound_WhenParticipationDoesNotExist()
    {
        // Act
        HttpResponseMessage response = await _authorizedHttpClient.GetAsync(
            $"/meets/{_meetId}/participations/{int.MaxValue}/weight-category?bodyWeight=90", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task ReturnsForbidden_WhenNotAdmin()
    {
        // Act
        HttpResponseMessage response = await _nonAdminHttpClient.GetAsync(Path("bodyWeight=90"), CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    private string Path(string query) =>
        $"/meets/{_meetId}/participations/{_participationId}/weight-category?{query}";
}
