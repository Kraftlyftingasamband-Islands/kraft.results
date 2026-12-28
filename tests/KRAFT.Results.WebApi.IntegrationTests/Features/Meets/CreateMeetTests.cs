using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.WebApi.IntegrationTests.Builders;
using KRAFT.Results.WebApi.IntegrationTests.Collections;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Meets;

[Collection(nameof(MeetsCollection))]
public sealed class CreateMeetTests(CollectionFixture fixture)
{
    private const string Path = "/meets";

    private readonly HttpClient _authorizedHttpClient = fixture.CreateAuthorizedHttpClient();
    private readonly HttpClient _nonAdminHttpClient = fixture.CreateNonAdminAuthorizedHttpClient();
    private readonly HttpClient _unauthorizedHttpClient = fixture.Factory!.CreateClient();

    [Fact]
    public async Task ReturnsCreated_WhenSuccessful()
    {
        // Arrange
        CreateMeetCommand command = new CreateMeetCommandBuilder().Build();

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(Path, command, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task ReturnsForbidden_WhenUserIsNotAdmin()
    {
        // Arrange
        CreateMeetCommand command = new CreateMeetCommandBuilder().Build();

        // Act
        HttpResponseMessage response = await _nonAdminHttpClient.PostAsJsonAsync(Path, command, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ReturnsUnauthorized_WhenHttpClientIsUnauthorized()
    {
        // Arrange
        CreateMeetCommand command = new CreateMeetCommandBuilder().Build();

        // Act
        HttpResponseMessage response = await _unauthorizedHttpClient.PostAsJsonAsync(Path, command, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ReturnsConflict_WithErrorCode_WhenMeetExists()
    {
        // Arrange
        CreateMeetCommand command = new CreateMeetCommandBuilder().Build();
        _ = await _authorizedHttpClient.PostAsJsonAsync(Path, command, CancellationToken.None);

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(Path, command, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        ErrorResponse? error = await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None);
        error.ShouldNotBeNull();
        error.Code.ShouldBe("Meets.AlreadyExists");
    }

    [Fact]
    public async Task ReturnsBadRequest_WhenTitleIsEmpty()
    {
        // Arrange
        CreateMeetCommand command = new CreateMeetCommandBuilder()
            .WithTitle(string.Empty)
            .Build();

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(Path, command, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task ReturnsBadRequest_WhenDateIsBefore1900()
    {
        // Arrange
        CreateMeetCommand command = new CreateMeetCommandBuilder()
            .WithStartDate(new DateOnly(1899, 1, 1))
            .Build();

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(Path, command, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task ReturnsBadRequest_WhenMeetTypeDoesNotExist()
    {
        // Arrange
        CreateMeetCommand command = new CreateMeetCommandBuilder()
            .WithMeetTypeId(int.MaxValue)
            .Build();

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(Path, command, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task ReturnsBadRequest_WhenEndDateIsBeforeStartDate()
    {
        // Arrange
        CreateMeetCommand command = new CreateMeetCommandBuilder()
            .WithStartDate(new DateOnly(2025, 6, 15))
            .WithEndDate(new DateOnly(2025, 6, 14))
            .Build();

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(Path, command, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        ErrorResponse? error = await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None);
        error.ShouldNotBeNull();
        error.Code.ShouldBe("Meets.EndDateBeforeStartDate");
    }

    [Fact]
    public async Task ReturnsBadRequest_WhenResultModeIsInvalid()
    {
        // Arrange
        CreateMeetCommand command = new CreateMeetCommandBuilder()
            .WithResultModeId(99)
            .Build();

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(Path, command, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        ErrorResponse? error = await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None);
        error.ShouldNotBeNull();
        error.Code.ShouldBe("Meets.InvalidResultMode");
    }

    [Fact]
    public async Task ReturnsBadRequest_WhenResultModeIsZero()
    {
        // Arrange
        CreateMeetCommand command = new CreateMeetCommandBuilder()
            .WithResultModeId(0)
            .Build();

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(Path, command, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        ErrorResponse? error = await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None);
        error.ShouldNotBeNull();
        error.Code.ShouldBe("Meets.InvalidResultMode");
    }

    [Fact]
    public async Task ReturnsBadRequest_WhenTextIsTooLong()
    {
        // Arrange
        CreateMeetCommand command = new CreateMeetCommandBuilder()
            .WithText(new string('A', 8001))
            .Build();

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(Path, command, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        ErrorResponse? error = await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None);
        error.ShouldNotBeNull();
        error.Code.ShouldBe("Meets.TextTooLong");
    }

    [Fact]
    public async Task ReturnsBadRequest_WhenLocationIsTooLong()
    {
        // Arrange
        CreateMeetCommand command = new CreateMeetCommandBuilder()
            .WithLocation(new string('A', 51))
            .Build();

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(Path, command, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        ErrorResponse? error = await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None);
        error.ShouldNotBeNull();
        error.Code.ShouldBe("Meets.LocationTooLong");
    }

    [Fact]
    public async Task ReturnsCreated_WhenEndDateIsNull()
    {
        // Arrange
        CreateMeetCommand command = new CreateMeetCommandBuilder()
            .WithEndDate(null)
            .Build();

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(Path, command, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task ReturnsCreated_WhenEndDateEqualsStartDate()
    {
        // Arrange
        DateOnly date = new(2025, 6, 15);
        CreateMeetCommand command = new CreateMeetCommandBuilder()
            .WithStartDate(date)
            .WithEndDate(date)
            .Build();

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(Path, command, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task ReturnsCreated_WhenAllSettingsFieldsAreProvided()
    {
        // Arrange
        CreateMeetCommand command = new CreateMeetCommandBuilder()
            .WithStartDate(new DateOnly(2025, 6, 15))
            .WithEndDate(new DateOnly(2025, 6, 16))
            .WithCalcPlaces(false)
            .WithText("Some description")
            .WithLocation("Reykjavik")
            .WithPublishedResults(false)
            .WithResultModeId(2)
            .WithPublishedInCalendar(false)
            .WithIsInTeamCompetition(false)
            .WithShowTeamPoints(false)
            .WithRecordsPossible(false)
            .WithIsRaw(true)
            .Build();

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(Path, command, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task StoresShowBodyWeightAsTrue_WhenRequestAsksToHideIt()
    {
        // Arrange
        JsonObject body = JsonSerializer.SerializeToNode(new CreateMeetCommandBuilder().Build(), JsonSerializerOptions.Web)!.AsObject();
        body["showBodyWeight"] = false;

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(Path, body, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        string slug = response.Headers.Location!.ToString().TrimStart('/');

        try
        {
            MeetDetails? details = await _authorizedHttpClient.GetFromJsonAsync<MeetDetails>($"{Path}/{slug}", CancellationToken.None);
            details.ShouldNotBeNull();
            details.ShowBodyWeight.ShouldBeTrue();
        }
        finally
        {
            await _authorizedHttpClient.DeleteAsync($"{Path}/{slug}", CancellationToken.None);
        }
    }

    [Fact]
    public async Task StoresIsInternational_WhenSet()
    {
        // Arrange
        CreateMeetCommand command = new CreateMeetCommandBuilder()
            .WithIsInternational(true)
            .WithShowTeamPoints(false)
            .Build();

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(Path, command, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        string slug = response.Headers.Location!.ToString().TrimStart('/');

        try
        {
            MeetDetails? details = await _authorizedHttpClient.GetFromJsonAsync<MeetDetails>($"{Path}/{slug}", CancellationToken.None);
            details.ShouldNotBeNull();
            details.IsInternational.ShouldBeTrue();
        }
        finally
        {
            await _authorizedHttpClient.DeleteAsync($"{Path}/{slug}", CancellationToken.None);
        }
    }

    [Fact]
    public async Task StoresDomestic_WhenIsInternationalIsOmitted()
    {
        // Arrange
        object command = new
        {
            Title = Guid.NewGuid().ToString(),
            StartDate = new DateOnly(2025, 6, 15),
        };

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(Path, command, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        string slug = response.Headers.Location!.ToString().TrimStart('/');

        try
        {
            MeetDetails? details = await _authorizedHttpClient.GetFromJsonAsync<MeetDetails>($"{Path}/{slug}", CancellationToken.None);
            details.ShouldNotBeNull();
            details.IsInternational.ShouldBeFalse();
        }
        finally
        {
            await _authorizedHttpClient.DeleteAsync($"{Path}/{slug}", CancellationToken.None);
        }
    }

    [Theory]
    [InlineData(true, true, true, false, "Meets.TeamSettingsOnInternationalMeet")]
    [InlineData(true, true, false, true, "Meets.TeamSettingsOnInternationalMeet")]
    [InlineData(true, false, true, true, "Meets.TeamSettingsOnInternationalMeet")]
    [InlineData(false, false, true, false, "Meets.TeamSettingsWithoutCalcPlaces")]
    [InlineData(false, false, false, true, "Meets.TeamSettingsWithoutCalcPlaces")]
    public async Task ReturnsBadRequest_WhenTeamSettingsContradictMeet(
        bool isInternational,
        bool calcPlaces,
        bool isInTeamCompetition,
        bool showTeamPoints,
        string expectedCode)
    {
        // Arrange
        CreateMeetCommand command = new CreateMeetCommandBuilder()
            .WithIsInternational(isInternational)
            .WithCalcPlaces(calcPlaces)
            .WithIsInTeamCompetition(isInTeamCompetition)
            .WithShowTeamPoints(showTeamPoints)
            .Build();

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(Path, command, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        ErrorResponse? error = await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None);
        error.ShouldNotBeNull();
        error.Code.ShouldBe(expectedCode);
    }

    [Fact]
    public async Task StoresShowTeamPoints_WhenMeetIsOutsideTeamCompetition()
    {
        // Arrange
        CreateMeetCommand command = new CreateMeetCommandBuilder()
            .WithIsInTeamCompetition(false)
            .WithShowTeamPoints(true)
            .Build();

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(Path, command, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        string slug = response.Headers.Location!.ToString().TrimStart('/');

        try
        {
            MeetDetails? details = await _authorizedHttpClient.GetFromJsonAsync<MeetDetails>($"{Path}/{slug}", CancellationToken.None);
            details.ShouldNotBeNull();
            details.ShowTeamPoints.ShouldBeTrue();
            details.IsInTeamCompetition.ShouldBeFalse();
        }
        finally
        {
            await _authorizedHttpClient.DeleteAsync($"{Path}/{slug}", CancellationToken.None);
        }
    }

    [Fact]
    public async Task KeepsCalcPlaces_WhenMeetIsInternational()
    {
        // Arrange
        CreateMeetCommand command = new CreateMeetCommandBuilder()
            .WithIsInternational(true)
            .WithShowTeamPoints(false)
            .Build();

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(Path, command, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        string slug = response.Headers.Location!.ToString().TrimStart('/');

        try
        {
            MeetDetails? details = await _authorizedHttpClient.GetFromJsonAsync<MeetDetails>($"{Path}/{slug}", CancellationToken.None);
            details.ShouldNotBeNull();
            details.CalculatePlaces.ShouldBeTrue();
        }
        finally
        {
            await _authorizedHttpClient.DeleteAsync($"{Path}/{slug}", CancellationToken.None);
        }
    }

    [Fact]
    public async Task StoresRegistrationOpeningAndChampionship_WhenSet()
    {
        // Arrange
        CreateMeetCommand command = new CreateMeetCommandBuilder()
            .WithStartDate(new DateOnly(2027, 2, 6))
            .WithRegistrationOpensOn(new DateOnly(2027, 1, 16))
            .WithIsChampionship(true)
            .Build();

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(Path, command, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        string slug = response.Headers.Location!.ToString().TrimStart('/');

        try
        {
            MeetDetails? details = await _authorizedHttpClient.GetFromJsonAsync<MeetDetails>($"{Path}/{slug}", CancellationToken.None);
            details.ShouldNotBeNull();
            details.RegistrationOpensOn.ShouldBe(new DateOnly(2027, 1, 16));
            details.IsChampionship.ShouldBeTrue();
        }
        finally
        {
            await _authorizedHttpClient.DeleteAsync($"{Path}/{slug}", CancellationToken.None);
        }
    }

    [Theory]
    [InlineData(false, "2027-01-17", ErrorCodes.MeetsRegistrationOpensAfterDeadline)]
    [InlineData(true, "2027-01-06", ErrorCodes.MeetsRegistrationOnInternationalMeet)]
    public async Task ReturnsBadRequest_WhenRegistrationOpeningIsRefused(bool isInternational, string registrationOpensOn, string expectedCode)
    {
        // Arrange
        CreateMeetCommand command = new CreateMeetCommandBuilder()
            .WithStartDate(new DateOnly(2027, 2, 6))
            .WithIsInternational(isInternational)
            .WithShowTeamPoints(!isInternational)
            .WithRegistrationOpensOn(DateOnly.Parse(registrationOpensOn, CultureInfo.InvariantCulture))
            .Build();

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(Path, command, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        ErrorResponse? error = await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None);
        error.ShouldNotBeNull();
        error.Code.ShouldBe(expectedCode);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task StoresAgeGroups_WhenSet(bool isInternational)
    {
        // Arrange
        CreateMeetCommand command = new CreateMeetCommandBuilder()
            .WithIsInternational(isInternational)
            .WithShowTeamPoints(!isInternational)
            .WithAgeGroups(MeetAgeGroups.Juniors | MeetAgeGroups.Masters)
            .Build();

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(Path, command, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        string slug = response.Headers.Location!.ToString().TrimStart('/');

        try
        {
            MeetDetails? details = await _authorizedHttpClient.GetFromJsonAsync<MeetDetails>($"{Path}/{slug}", CancellationToken.None);
            details.ShouldNotBeNull();
            details.AgeGroups.ShouldBe(MeetAgeGroups.Juniors | MeetAgeGroups.Masters);
        }
        finally
        {
            await _authorizedHttpClient.DeleteAsync($"{Path}/{slug}", CancellationToken.None);
        }
    }

    [Fact]
    public async Task StoresOpen_WhenNoAgeGroupsAreSent()
    {
        // Arrange
        JsonObject body = JsonSerializer.SerializeToNode(new CreateMeetCommandBuilder().Build(), JsonSerializerOptions.Web)!.AsObject();
        body.Remove("ageGroups");

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(Path, body, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        string slug = response.Headers.Location!.ToString().TrimStart('/');

        try
        {
            MeetDetails? details = await _authorizedHttpClient.GetFromJsonAsync<MeetDetails>($"{Path}/{slug}", CancellationToken.None);
            details.ShouldNotBeNull();
            details.AgeGroups.ShouldBe(MeetAgeGroups.Open);
        }
        finally
        {
            await _authorizedHttpClient.DeleteAsync($"{Path}/{slug}", CancellationToken.None);
        }
    }

    [Theory]
    [InlineData(MeetAgeGroups.None, false)]
    [InlineData(MeetAgeGroups.None, true)]
    [InlineData((MeetAgeGroups)8, false)]
    public async Task ReturnsBadRequest_WhenAgeGroupsAreNoneOrUndefined(MeetAgeGroups ageGroups, bool isInternational)
    {
        // Arrange
        CreateMeetCommand command = new CreateMeetCommandBuilder()
            .WithIsInternational(isInternational)
            .WithShowTeamPoints(!isInternational)
            .WithAgeGroups(ageGroups)
            .Build();

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(Path, command, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        ErrorResponse? error = await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None);
        error.ShouldNotBeNull();
        error.Code.ShouldBe(ErrorCodes.MeetsAgeGroupsRequired);
    }
}
