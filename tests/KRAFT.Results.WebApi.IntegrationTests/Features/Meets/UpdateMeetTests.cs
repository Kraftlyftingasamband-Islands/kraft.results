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
public sealed class UpdateMeetTests(CollectionFixture fixture)
{
    private const string BasePath = "/meets";

    private readonly HttpClient _authorizedHttpClient = fixture.CreateAuthorizedHttpClient();
    private readonly HttpClient _nonAdminHttpClient = fixture.CreateNonAdminAuthorizedHttpClient();
    private readonly HttpClient _unauthorizedHttpClient = fixture.Factory!.CreateClient();

    [Fact]
    public async Task ReturnsOk_WhenSuccessful()
    {
        // Arrange
        string slug = await CreateMeetAsync();
        UpdateMeetCommand command = new UpdateMeetCommandBuilder()
            .WithTitle("Updated Title")
            .Build();

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.PutAsJsonAsync($"{BasePath}/{slug}", command, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task KeepsSlug_WhenTitleAndStartDateChange()
    {
        // Arrange
        string slug = await CreateMeetAsync();
        UpdateMeetCommand command = new UpdateMeetCommandBuilder()
            .WithTitle($"Renamed {Guid.NewGuid():N}")
            .WithStartDate(new DateOnly(2001, 1, 1))
            .Build();

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.PutAsJsonAsync($"{BasePath}/{slug}", command, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        MeetDetails? details = await _authorizedHttpClient.GetFromJsonAsync<MeetDetails>($"{BasePath}/{slug}", CancellationToken.None);
        details.ShouldNotBeNull();
        details.Slug.ShouldBe(slug);
        details.StartDate.ShouldBe(new DateOnly(2001, 1, 1));
    }

    [Fact]
    public async Task ReturnsNotFound_WithErrorCode_WhenMeetDoesNotExist()
    {
        // Arrange
        UpdateMeetCommand command = new UpdateMeetCommandBuilder().Build();

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.PutAsJsonAsync($"{BasePath}/non-existent-slug", command, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        ErrorResponse? error = await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None);
        error.ShouldNotBeNull();
        error.Code.ShouldBe("Meets.NotFound");
    }

    [Fact]
    public async Task ReturnsForbidden_WhenUserIsNotAdmin()
    {
        // Arrange
        string slug = await CreateMeetAsync();
        UpdateMeetCommand command = new UpdateMeetCommandBuilder().Build();

        // Act
        HttpResponseMessage response = await _nonAdminHttpClient.PutAsJsonAsync($"{BasePath}/{slug}", command, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ReturnsUnauthorized_WhenNotAuthenticated()
    {
        // Arrange
        UpdateMeetCommand command = new UpdateMeetCommandBuilder().Build();

        // Act
        HttpResponseMessage response = await _unauthorizedHttpClient.PutAsJsonAsync($"{BasePath}/some-slug", command, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ReturnsBadRequest_WhenTitleIsEmpty()
    {
        // Arrange
        string slug = await CreateMeetAsync();
        UpdateMeetCommand command = new UpdateMeetCommandBuilder()
            .WithTitle(string.Empty)
            .Build();

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.PutAsJsonAsync($"{BasePath}/{slug}", command, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task ReturnsBadRequest_WhenDateIsBefore1900()
    {
        // Arrange
        string slug = await CreateMeetAsync();
        UpdateMeetCommand command = new UpdateMeetCommandBuilder()
            .WithStartDate(new DateOnly(1899, 1, 1))
            .Build();

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.PutAsJsonAsync($"{BasePath}/{slug}", command, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task ReturnsBadRequest_WhenMeetTypeDoesNotExist()
    {
        // Arrange
        string slug = await CreateMeetAsync();
        UpdateMeetCommand command = new UpdateMeetCommandBuilder()
            .WithMeetTypeId(int.MaxValue)
            .Build();

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.PutAsJsonAsync($"{BasePath}/{slug}", command, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task ReturnsBadRequest_WhenEndDateIsBeforeStartDate()
    {
        // Arrange
        string slug = await CreateMeetAsync();
        UpdateMeetCommand command = new UpdateMeetCommandBuilder()
            .WithStartDate(new DateOnly(2025, 6, 15))
            .WithEndDate(new DateOnly(2025, 6, 14))
            .Build();

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.PutAsJsonAsync($"{BasePath}/{slug}", command, CancellationToken.None);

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
        string slug = await CreateMeetAsync();
        UpdateMeetCommand command = new UpdateMeetCommandBuilder()
            .WithResultModeId(99)
            .Build();

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.PutAsJsonAsync($"{BasePath}/{slug}", command, CancellationToken.None);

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
        string slug = await CreateMeetAsync();
        UpdateMeetCommand command = new UpdateMeetCommandBuilder()
            .WithResultModeId(0)
            .Build();

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.PutAsJsonAsync($"{BasePath}/{slug}", command, CancellationToken.None);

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
        string slug = await CreateMeetAsync();
        UpdateMeetCommand command = new UpdateMeetCommandBuilder()
            .WithText(new string('A', 8001))
            .Build();

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.PutAsJsonAsync($"{BasePath}/{slug}", command, CancellationToken.None);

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
        string slug = await CreateMeetAsync();
        UpdateMeetCommand command = new UpdateMeetCommandBuilder()
            .WithLocation(new string('A', 51))
            .Build();

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.PutAsJsonAsync($"{BasePath}/{slug}", command, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        ErrorResponse? error = await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None);
        error.ShouldNotBeNull();
        error.Code.ShouldBe("Meets.LocationTooLong");
    }

    [Fact]
    public async Task ReturnsOk_WhenAllSettingsFieldsAreProvided()
    {
        // Arrange
        string slug = await CreateMeetAsync();
        UpdateMeetCommand command = new UpdateMeetCommandBuilder()
            .WithTitle("Updated With Settings")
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
        HttpResponseMessage response = await _authorizedHttpClient.PutAsJsonAsync($"{BasePath}/{slug}", command, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task KeepsShowBodyWeightFalse_WhenMeetIsUpdated()
    {
        // Arrange
        string slug = await CreateMeetAsync();
        await fixture.ExecuteSqlAsync($"UPDATE Meets SET ShowBodyWeight = 0 WHERE Slug = {slug}");
        JsonObject body = JsonSerializer.SerializeToNode(new UpdateMeetCommandBuilder().WithTitle("Updated Old Meet").Build(), JsonSerializerOptions.Web)!.AsObject();
        body["showBodyWeight"] = true;

        try
        {
            // Act
            HttpResponseMessage response = await _authorizedHttpClient.PutAsJsonAsync($"{BasePath}/{slug}", body, CancellationToken.None);

            // Assert
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
            MeetDetails? details = await _authorizedHttpClient.GetFromJsonAsync<MeetDetails>($"{BasePath}/{slug}", CancellationToken.None);
            details.ShouldNotBeNull();
            details.Title.ShouldBe("Updated Old Meet");
            details.ShowBodyWeight.ShouldBeFalse();
        }
        finally
        {
            await _authorizedHttpClient.DeleteAsync($"{BasePath}/{slug}", CancellationToken.None);
        }
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task StoresIsInternational_WhenChanged(bool createdAsInternational, bool updatedToInternational)
    {
        // Arrange
        CreateMeetCommand createCommand = new CreateMeetCommandBuilder()
            .WithIsInternational(createdAsInternational)
            .WithShowTeamPoints(!createdAsInternational)
            .Build();
        HttpResponseMessage createResponse = await _authorizedHttpClient.PostAsJsonAsync(BasePath, createCommand, CancellationToken.None);
        createResponse.EnsureSuccessStatusCode();
        string slug = createResponse.Headers.Location!.ToString().TrimStart('/');
        UpdateMeetCommand command = new UpdateMeetCommandBuilder()
            .WithIsInternational(updatedToInternational)
            .WithShowTeamPoints(!updatedToInternational)
            .Build();

        try
        {
            // Act
            HttpResponseMessage response = await _authorizedHttpClient.PutAsJsonAsync($"{BasePath}/{slug}", command, CancellationToken.None);

            // Assert
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
            MeetDetails? details = await _authorizedHttpClient.GetFromJsonAsync<MeetDetails>($"{BasePath}/{slug}", CancellationToken.None);
            details.ShouldNotBeNull();
            details.IsInternational.ShouldBe(updatedToInternational);
        }
        finally
        {
            await _authorizedHttpClient.DeleteAsync($"{BasePath}/{slug}", CancellationToken.None);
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
        string slug = await CreateMeetAsync();
        UpdateMeetCommand command = new UpdateMeetCommandBuilder()
            .WithIsInternational(isInternational)
            .WithCalcPlaces(calcPlaces)
            .WithIsInTeamCompetition(isInTeamCompetition)
            .WithShowTeamPoints(showTeamPoints)
            .Build();

        try
        {
            // Act
            HttpResponseMessage response = await _authorizedHttpClient.PutAsJsonAsync($"{BasePath}/{slug}", command, CancellationToken.None);

            // Assert
            response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
            ErrorResponse? error = await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None);
            error.ShouldNotBeNull();
            error.Code.ShouldBe(expectedCode);
        }
        finally
        {
            await _authorizedHttpClient.DeleteAsync($"{BasePath}/{slug}", CancellationToken.None);
        }
    }

    [Fact]
    public async Task KeepsStoredSettings_WhenTeamSettingsContradictMeet()
    {
        // Arrange
        CreateMeetCommand createCommand = new CreateMeetCommandBuilder()
            .WithIsInTeamCompetition(true)
            .Build();
        HttpResponseMessage createResponse = await _authorizedHttpClient.PostAsJsonAsync(BasePath, createCommand, CancellationToken.None);
        createResponse.EnsureSuccessStatusCode();
        string slug = createResponse.Headers.Location!.ToString().TrimStart('/');
        UpdateMeetCommand command = new UpdateMeetCommandBuilder()
            .WithIsInternational(true)
            .WithIsInTeamCompetition(true)
            .Build();

        try
        {
            // Act
            await _authorizedHttpClient.PutAsJsonAsync($"{BasePath}/{slug}", command, CancellationToken.None);

            // Assert
            MeetDetails? details = await _authorizedHttpClient.GetFromJsonAsync<MeetDetails>($"{BasePath}/{slug}", CancellationToken.None);
            details.ShouldNotBeNull();
            details.IsInternational.ShouldBeFalse();
            details.IsInTeamCompetition.ShouldBeTrue();
            details.ShowTeamPoints.ShouldBeTrue();
        }
        finally
        {
            await _authorizedHttpClient.DeleteAsync($"{BasePath}/{slug}", CancellationToken.None);
        }
    }

    [Fact]
    public async Task KeepsCalcPlaces_WhenMeetBecomesInternational()
    {
        // Arrange
        string slug = await CreateMeetAsync();
        UpdateMeetCommand command = new UpdateMeetCommandBuilder()
            .WithIsInternational(true)
            .WithShowTeamPoints(false)
            .Build();

        try
        {
            // Act
            HttpResponseMessage response = await _authorizedHttpClient.PutAsJsonAsync($"{BasePath}/{slug}", command, CancellationToken.None);

            // Assert
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
            MeetDetails? details = await _authorizedHttpClient.GetFromJsonAsync<MeetDetails>($"{BasePath}/{slug}", CancellationToken.None);
            details.ShouldNotBeNull();
            details.CalculatePlaces.ShouldBeTrue();
        }
        finally
        {
            await _authorizedHttpClient.DeleteAsync($"{BasePath}/{slug}", CancellationToken.None);
        }
    }

    [Fact]
    public async Task StoresRegistrationOpeningAndChampionship_WhenChanged()
    {
        // Arrange
        string slug = await CreateMeetAsync();
        UpdateMeetCommand command = new UpdateMeetCommandBuilder()
            .WithStartDate(new DateOnly(2027, 2, 6))
            .WithRegistrationOpensOn(new DateOnly(2027, 1, 16))
            .WithIsChampionship(true)
            .Build();

        try
        {
            // Act
            HttpResponseMessage response = await _authorizedHttpClient.PutAsJsonAsync($"{BasePath}/{slug}", command, CancellationToken.None);

            // Assert
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
            MeetDetails? details = await _authorizedHttpClient.GetFromJsonAsync<MeetDetails>($"{BasePath}/{slug}", CancellationToken.None);
            details.ShouldNotBeNull();
            details.RegistrationOpensOn.ShouldBe(new DateOnly(2027, 1, 16));
            details.IsChampionship.ShouldBeTrue();
        }
        finally
        {
            await _authorizedHttpClient.DeleteAsync($"{BasePath}/{slug}", CancellationToken.None);
        }
    }

    [Theory]
    [InlineData(false, "2027-01-17", ErrorCodes.MeetsRegistrationOpensAfterDeadline)]
    [InlineData(true, "2027-01-06", ErrorCodes.MeetsRegistrationOnInternationalMeet)]
    public async Task ReturnsBadRequest_WhenRegistrationOpeningIsRefused(bool isInternational, string registrationOpensOn, string expectedCode)
    {
        // Arrange
        string slug = await CreateMeetAsync();
        UpdateMeetCommand command = new UpdateMeetCommandBuilder()
            .WithStartDate(new DateOnly(2027, 2, 6))
            .WithIsInternational(isInternational)
            .WithShowTeamPoints(!isInternational)
            .WithRegistrationOpensOn(DateOnly.Parse(registrationOpensOn, CultureInfo.InvariantCulture))
            .Build();

        try
        {
            // Act
            HttpResponseMessage response = await _authorizedHttpClient.PutAsJsonAsync($"{BasePath}/{slug}", command, CancellationToken.None);

            // Assert
            response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
            ErrorResponse? error = await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None);
            error.ShouldNotBeNull();
            error.Code.ShouldBe(expectedCode);
        }
        finally
        {
            await _authorizedHttpClient.DeleteAsync($"{BasePath}/{slug}", CancellationToken.None);
        }
    }

    [Fact]
    public async Task ReturnsBadRequest_WhenOnlyStartDateMovesPastOpeningDeadline()
    {
        // Arrange
        CreateMeetCommand createCommand = new CreateMeetCommandBuilder()
            .WithStartDate(new DateOnly(2027, 2, 6))
            .WithRegistrationOpensOn(new DateOnly(2027, 1, 16))
            .Build();
        HttpResponseMessage createResponse = await _authorizedHttpClient.PostAsJsonAsync(BasePath, createCommand, CancellationToken.None);
        createResponse.EnsureSuccessStatusCode();
        string slug = createResponse.Headers.Location!.ToString().TrimStart('/');
        UpdateMeetCommand command = new UpdateMeetCommandBuilder()
            .WithTitle(createCommand.Title)
            .WithStartDate(new DateOnly(2027, 2, 5))
            .WithRegistrationOpensOn(new DateOnly(2027, 1, 16))
            .Build();

        try
        {
            // Act
            HttpResponseMessage response = await _authorizedHttpClient.PutAsJsonAsync($"{BasePath}/{slug}", command, CancellationToken.None);

            // Assert
            response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
            ErrorResponse? error = await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None);
            error.ShouldNotBeNull();
            error.Code.ShouldBe(ErrorCodes.MeetsRegistrationOpensAfterDeadline);
        }
        finally
        {
            await _authorizedHttpClient.DeleteAsync($"{BasePath}/{slug}", CancellationToken.None);
        }
    }

    [Fact]
    public async Task StoresAgeGroups_WhenChanged()
    {
        // Arrange
        string slug = await CreateMeetAsync();
        UpdateMeetCommand command = new UpdateMeetCommandBuilder()
            .WithAgeGroups(MeetAgeGroups.Juniors | MeetAgeGroups.Open | MeetAgeGroups.Masters)
            .Build();

        try
        {
            // Act
            HttpResponseMessage response = await _authorizedHttpClient.PutAsJsonAsync($"{BasePath}/{slug}", command, CancellationToken.None);

            // Assert
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
            MeetDetails? details = await _authorizedHttpClient.GetFromJsonAsync<MeetDetails>($"{BasePath}/{slug}", CancellationToken.None);
            details.ShouldNotBeNull();
            details.AgeGroups.ShouldBe(MeetAgeGroups.Juniors | MeetAgeGroups.Open | MeetAgeGroups.Masters);
        }
        finally
        {
            await _authorizedHttpClient.DeleteAsync($"{BasePath}/{slug}", CancellationToken.None);
        }
    }

    [Theory]
    [InlineData(MeetAgeGroups.None, false)]
    [InlineData(MeetAgeGroups.None, true)]
    [InlineData((MeetAgeGroups)8, false)]
    public async Task ReturnsBadRequest_WhenAgeGroupsAreNoneOrUndefined(MeetAgeGroups ageGroups, bool isInternational)
    {
        // Arrange
        string slug = await CreateMeetAsync();
        UpdateMeetCommand command = new UpdateMeetCommandBuilder()
            .WithIsInternational(isInternational)
            .WithShowTeamPoints(!isInternational)
            .WithAgeGroups(ageGroups)
            .Build();

        try
        {
            // Act
            HttpResponseMessage response = await _authorizedHttpClient.PutAsJsonAsync($"{BasePath}/{slug}", command, CancellationToken.None);

            // Assert
            response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
            ErrorResponse? error = await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None);
            error.ShouldNotBeNull();
            error.Code.ShouldBe(ErrorCodes.MeetsAgeGroupsRequired);
        }
        finally
        {
            await _authorizedHttpClient.DeleteAsync($"{BasePath}/{slug}", CancellationToken.None);
        }
    }

    [Fact]
    public async Task ReturnsBadRequestAndChangesNothing_WhenNoAgeGroupsAreSent()
    {
        // Arrange
        string slug = await CreateMeetAsync();
        MeetDetails before = (await _authorizedHttpClient.GetFromJsonAsync<MeetDetails>($"{BasePath}/{slug}", CancellationToken.None))!;
        JsonObject body = JsonSerializer.SerializeToNode(
            new UpdateMeetCommandBuilder().WithTitle($"Renamed {Guid.NewGuid():N}").Build(),
            JsonSerializerOptions.Web)!.AsObject();
        body.Remove("ageGroups");

        try
        {
            // Act
            HttpResponseMessage response = await _authorizedHttpClient.PutAsJsonAsync($"{BasePath}/{slug}", body, CancellationToken.None);

            // Assert
            response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
            ErrorResponse? error = await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None);
            error.ShouldNotBeNull();
            error.Code.ShouldBe(ErrorCodes.MeetsAgeGroupsRequired);
            MeetDetails? after = await _authorizedHttpClient.GetFromJsonAsync<MeetDetails>($"{BasePath}/{slug}", CancellationToken.None);
            after.ShouldNotBeNull();
            after.Title.ShouldBe(before.Title);
            after.AgeGroups.ShouldBe(before.AgeGroups);
        }
        finally
        {
            await _authorizedHttpClient.DeleteAsync($"{BasePath}/{slug}", CancellationToken.None);
        }
    }

    private async Task<string> CreateMeetAsync()
    {
        CreateMeetCommand createCommand = new CreateMeetCommandBuilder().Build();
        HttpResponseMessage createResponse = await _authorizedHttpClient.PostAsJsonAsync(BasePath, createCommand, CancellationToken.None);
        createResponse.EnsureSuccessStatusCode();

        string? location = createResponse.Headers.Location?.ToString();
        location.ShouldNotBeNull();

        return location.TrimStart('/');
    }
}
