using System.Net;
using System.Net.Http.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Users;
using KRAFT.Results.WebApi.IntegrationTests.Builders;
using KRAFT.Results.WebApi.IntegrationTests.Collections;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Users;

[Collection(nameof(UsersCollection))]
public sealed class ChangeUserRoleTests(CollectionFixture fixture)
{
    private const string BasePath = "/users";

    private readonly HttpClient _authorizedHttpClient = fixture.CreateAuthorizedHttpClient();
    private readonly HttpClient _nonAdminHttpClient = fixture.CreateNonAdminAuthorizedHttpClient();
    private readonly HttpClient _unauthorizedHttpClient = fixture.Factory!.CreateClient();

    [Fact]
    public async Task ReturnsOk_WhenSuccessful()
    {
        // Arrange
        int userId = await CreateUserAsync();
        ChangeUserRoleCommand command = new(["Admin"]);

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.PatchAsJsonAsync(
            $"{BasePath}/{userId}/role", command, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        UserEditDetails details = await GetEditDetailsAsync(userId);
        details.Roles.ShouldBe(["Admin"]);
    }

    [Fact]
    public async Task ReturnsOk_WhenAdminIsAlreadyAssigned()
    {
        // Arrange
        int userId = await CreateUserAsync();
        ChangeUserRoleCommand command = new(["Admin"]);
        HttpResponseMessage assignResponse = await _authorizedHttpClient.PatchAsJsonAsync(
            $"{BasePath}/{userId}/role", command, CancellationToken.None);
        assignResponse.StatusCode.ShouldBe(HttpStatusCode.OK);

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.PatchAsJsonAsync(
            $"{BasePath}/{userId}/role", command, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        UserEditDetails details = await GetEditDetailsAsync(userId);
        details.Roles.ShouldBe(["Admin"]);
    }

    [Fact]
    public async Task ReturnsOk_WhenMeetOperatorIsAssigned()
    {
        // Arrange
        int userId = await CreateUserAsync();
        ChangeUserRoleCommand command = new(["MeetOperator"]);

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.PatchAsJsonAsync(
            $"{BasePath}/{userId}/role", command, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        UserEditDetails details = await GetEditDetailsAsync(userId);
        details.Roles.ShouldBe(["MeetOperator"]);
    }

    [Fact]
    public async Task ReturnsOk_WhenAdminAndMeetOperatorAreAssigned()
    {
        // Arrange
        int userId = await CreateUserAsync();
        ChangeUserRoleCommand command = new(["Admin", "MeetOperator"]);

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.PatchAsJsonAsync(
            $"{BasePath}/{userId}/role", command, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        UserEditDetails details = await GetEditDetailsAsync(userId);
        details.Roles.Order().ShouldBe(["Admin", "MeetOperator"]);
    }

    [Fact]
    public async Task ReturnsNotFound_WhenUserDoesNotExist()
    {
        // Arrange
        ChangeUserRoleCommand command = new(["Admin"]);

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.PatchAsJsonAsync(
            $"{BasePath}/{int.MaxValue}/role", command, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        ErrorResponse? error = await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None);
        error.ShouldNotBeNull();
        error.Code.ShouldBe("Users.NotFound");
    }

    [Fact]
    public async Task ReturnsConflict_WhenRemovingOwnRole()
    {
        // Arrange
        int selfUserId = await GetSeededUserIdAsync();
        ChangeUserRoleCommand command = new([]);

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.PatchAsJsonAsync(
            $"{BasePath}/{selfUserId}/role", command, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        ErrorResponse? error = await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None);
        error.ShouldNotBeNull();
        error.Code.ShouldBe("Users.CannotChangeOwnRole");
        UserEditDetails details = await GetEditDetailsAsync(selfUserId);
        details.Roles.ShouldBe(["Admin"]);
    }

    [Theory]
    [InlineData("SuperAdmin")]
    [InlineData("Editor")]
    [InlineData("User")]
    public async Task ReturnsBadRequest_WhenRoleIsNotAdmin(string roleName)
    {
        // Arrange
        int userId = await CreateUserAsync();
        ChangeUserRoleCommand command = new([roleName]);

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.PatchAsJsonAsync(
            $"{BasePath}/{userId}/role", command, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        ErrorResponse? error = await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None);
        error.ShouldNotBeNull();
        error.Code.ShouldBe("Users.RoleNotFound");
    }

    [Fact]
    public async Task ReturnsBadRequest_WhenAdminIsSentWithAnotherRole()
    {
        // Arrange
        int userId = await CreateUserAsync();
        ChangeUserRoleCommand command = new(["Admin", "Editor"]);

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.PatchAsJsonAsync(
            $"{BasePath}/{userId}/role", command, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        ErrorResponse? error = await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None);
        error.ShouldNotBeNull();
        error.Code.ShouldBe("Users.RoleNotFound");
        UserEditDetails details = await GetEditDetailsAsync(userId);
        details.Roles.ShouldBeEmpty();
    }

    [Fact]
    public async Task ReturnsOk_WhenRolesEmpty()
    {
        // Arrange
        int userId = await CreateUserAsync();
        ChangeUserRoleCommand command = new([]);

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.PatchAsJsonAsync(
            $"{BasePath}/{userId}/role", command, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        UserEditDetails details = await GetEditDetailsAsync(userId);
        details.Roles.ShouldBeEmpty();
    }

    [Fact]
    public async Task ReturnsOk_WhenAdminIsRemovedDuringReconciliation()
    {
        // Arrange
        int userId = await CreateUserAsync();
        HttpResponseMessage assignResponse = await _authorizedHttpClient.PatchAsJsonAsync(
            $"{BasePath}/{userId}/role", new ChangeUserRoleCommand(["Admin"]), CancellationToken.None);
        assignResponse.StatusCode.ShouldBe(HttpStatusCode.OK);

        ChangeUserRoleCommand reconcileCommand = new([]);

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.PatchAsJsonAsync(
            $"{BasePath}/{userId}/role", reconcileCommand, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        UserEditDetails details = await GetEditDetailsAsync(userId);
        details.Roles.ShouldBeEmpty();
    }

    [Fact]
    public async Task ReturnsForbidden_WhenUserIsNotAdmin()
    {
        // Arrange
        int userId = await CreateUserAsync();
        ChangeUserRoleCommand command = new(["Admin"]);

        // Act
        HttpResponseMessage response = await _nonAdminHttpClient.PatchAsJsonAsync(
            $"{BasePath}/{userId}/role", command, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ReturnsUnauthorized_WhenNotAuthenticated()
    {
        // Arrange
        ChangeUserRoleCommand command = new(["Admin"]);

        // Act
        HttpResponseMessage response = await _unauthorizedHttpClient.PatchAsJsonAsync(
            $"{BasePath}/1/role", command, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    private async Task<UserEditDetails> GetEditDetailsAsync(int userId)
    {
        UserEditDetails? details = await _authorizedHttpClient.GetFromJsonAsync<UserEditDetails>(
            $"{BasePath}/{userId}/edit", CancellationToken.None);
        details.ShouldNotBeNull();
        return details;
    }

    private async Task<int> CreateUserAsync()
    {
        CreateUserCommand createCommand = new CreateUserCommandBuilder().Build();
        HttpResponseMessage createResponse = await _authorizedHttpClient.PostAsJsonAsync(BasePath, createCommand, CancellationToken.None);
        createResponse.EnsureSuccessStatusCode();

        List<UserSummary>? users = await _authorizedHttpClient.GetFromJsonAsync<List<UserSummary>>(BasePath, CancellationToken.None);
        UserSummary user = users!.First(u => u.Email == createCommand.Email);

        return user.UserId;
    }

    private async Task<int> GetSeededUserIdAsync()
    {
        List<UserSummary>? users = await _authorizedHttpClient.GetFromJsonAsync<List<UserSummary>>(BasePath, CancellationToken.None);
        UserSummary user = users!.First(u => u.Email == Constants.TestUser.Email);
        return user.UserId;
    }
}
