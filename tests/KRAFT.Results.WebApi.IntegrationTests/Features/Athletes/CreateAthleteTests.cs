using System.Net;
using System.Net.Http.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Contracts.Clubs;
using KRAFT.Results.WebApi.IntegrationTests.Builders;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.ValueObjects;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Athletes;

[Collection(nameof(AthletesCollection))]
public sealed class CreateAthleteTests(CollectionFixture fixture)
{
    private const string Path = "/athletes";

    private readonly HttpClient _authorizedHttpClient = fixture.CreateAuthorizedHttpClient();
    private readonly HttpClient _unauthorizedHttpClient = fixture.Factory!.CreateClient();

    [Fact]
    public async Task ReturnsCreated_WhenSuccessful()
    {
        // Arrange
        CreateAthleteCommand command = new CreateAthleteCommandBuilder().Build();

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(Path, command, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task ReturnsIdAndSlugOfCreatedAthlete_WhenSuccessful()
    {
        // Arrange
        CreateAthleteCommand command = new CreateAthleteCommandBuilder().Build();
        string expectedSlug = Slug.Create($"{command.FirstName} {command.LastName}");

        try
        {
            // Act
            HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(Path, command, CancellationToken.None);

            // Assert
            response.StatusCode.ShouldBe(HttpStatusCode.Created);
            CreateAthleteResponse? body = await response.Content.ReadFromJsonAsync<CreateAthleteResponse>(CancellationToken.None);
            body.ShouldNotBeNull();
            body.Slug.ShouldBe(expectedSlug);
            body.AthleteId.ShouldBePositive();
        }
        finally
        {
            await _authorizedHttpClient.DeleteAsync($"{Path}/{expectedSlug}", CancellationToken.None);
        }
    }

    [Fact]
    public async Task ReturnsUnauthorized_WhenHttpClientIsUnauthorized()
    {
        // Arrange
        CreateAthleteCommand command = new CreateAthleteCommandBuilder().Build();

        // Act
        HttpResponseMessage response = await _unauthorizedHttpClient.PostAsJsonAsync(Path, command, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ReturnsConflict_WhenAthleteExists()
    {
        // Arrange
        CreateAthleteCommand command = new CreateAthleteCommandBuilder()
            .WithFirstName(Constants.TestAthleteFirstName)
            .WithLastName(Constants.TestAthleteLastName)
            .WithDateOfBirth(Constants.TestAthleteDateOfBirth)
            .Build();

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(Path, command, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task ReturnsBadRequest_WhenCountryCodeIsInvalid()
    {
        // Arrange
        CreateAthleteCommand command = new CreateAthleteCommandBuilder()
            .WithCountryCode("XYZ")
            .Build();

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(Path, command, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task ReturnsBadRequest_WhenTeamIdDoesNotExist()
    {
        // Arrange
        CreateAthleteCommand command = new CreateAthleteCommandBuilder()
            .WithClubId(int.MaxValue)
            .Build();

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(Path, command, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task ReturnsBadRequestWithClubRequired_WhenClubIsMissing()
    {
        // Arrange
        CreateAthleteCommand command = new CreateAthleteCommandBuilder()
            .WithClubId(null)
            .Build();

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(Path, command, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        ErrorResponse? error = await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None);
        error.ShouldNotBeNull();
        error.Code.ShouldBe("Athletes.ClubRequired");
    }

    [Fact]
    public async Task CreatesNoAthlete_WhenClubIsMissing()
    {
        // Arrange
        CreateAthleteCommand command = new CreateAthleteCommandBuilder()
            .WithClubId(null)
            .Build();
        string slug = Slug.Create($"{command.FirstName} {command.LastName}");

        // Act
        await _authorizedHttpClient.PostAsJsonAsync(Path, command, CancellationToken.None);

        // Assert
        HttpResponseMessage details = await _authorizedHttpClient.GetAsync($"{Path}/{slug}", CancellationToken.None);
        details.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task ReturnsCreated_WhenForeignGuestHasClubOfTheirCountry()
    {
        // Arrange
        CreateClubCommand clubCommand = new CreateClubCommandBuilder().WithCountryCode("SWE").Build();
        HttpResponseMessage clubResponse = await _authorizedHttpClient.PostAsJsonAsync("/teams", clubCommand, CancellationToken.None);
        clubResponse.EnsureSuccessStatusCode();
        int clubId = int.Parse(clubResponse.Headers.Location!.ToString().TrimStart('/'), System.Globalization.CultureInfo.InvariantCulture);

        CreateAthleteCommand command = new CreateAthleteCommandBuilder()
            .WithCountryCode("SWE")
            .WithClubId(clubId)
            .Build();

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(Path, command, CancellationToken.None);

        // Assert
        try
        {
            response.StatusCode.ShouldBe(HttpStatusCode.Created);
        }
        finally
        {
            await _authorizedHttpClient.DeleteAsync($"{Path}/{Slug.Create($"{command.FirstName} {command.LastName}")}", CancellationToken.None);
            await _authorizedHttpClient.DeleteAsync($"/teams/{Slug.Create(clubCommand.Title)}", CancellationToken.None);
        }
    }

    [Fact]
    public async Task ReturnsBadRequest_WhenFirstNameIsEmpty()
    {
        // Arrange
        CreateAthleteCommand command = new CreateAthleteCommandBuilder()
            .WithFirstName(string.Empty)
            .Build();

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(Path, command, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task ReturnsBadRequest_WhenLastNameIsEmpty()
    {
        // Arrange
        CreateAthleteCommand command = new CreateAthleteCommandBuilder()
            .WithLastName(string.Empty)
            .Build();

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(Path, command, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task ReturnsBadRequest_WhenGenderIsInvalid()
    {
        // Arrange
        CreateAthleteCommand command = new CreateAthleteCommandBuilder()
            .WithGender("X")
            .Build();

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(Path, command, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task ReturnsBadRequest_WhenDateOfBirthIsInTheFuture()
    {
        // Arrange
        DateOnly futureDate = DateOnly.FromDateTime(DateTime.Today.AddDays(1));
        CreateAthleteCommand command = new CreateAthleteCommandBuilder()
            .WithDateOfBirth(futureDate)
            .Build();

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(Path, command, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }
}
