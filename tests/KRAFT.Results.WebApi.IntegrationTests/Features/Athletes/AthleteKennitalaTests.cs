using System.Net;
using System.Net.Http.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.WebApi.IntegrationTests.Builders;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.IntegrationTests.Features.Athletes.Claims;
using KRAFT.Results.WebApi.IntegrationTests.Features.Clubs.ClubAdmins;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Athletes;

[Collection(nameof(UsersCollection))]
public sealed class AthleteKennitalaTests(CollectionFixture fixture) : IAsyncDisposable
{
    private readonly HttpClient _admin = fixture.CreateAuthorizedHttpClient();
    private readonly HttpClient _anonymous = fixture.Factory!.CreateClient();
    private readonly List<ClaimTestUser> _users = [];

    public ValueTask DisposeAsync()
    {
        _admin.Dispose();
        _anonymous.Dispose();

        foreach (ClaimTestUser user in _users)
        {
            user.Client.Dispose();
        }

        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task GlobalAdmin_SavesKennitalaTypedWithoutHyphen_AndReadsItFormatted()
    {
        // Arrange
        (string slug, string kennitala) = await CreateAthleteAsync();

        // Act
        HttpResponseMessage response = await KennitalaTestApi.PutAsync(_admin, slug, kennitala);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await KennitalaTestApi.ReadAsync(_admin, slug)).ShouldBe(KennitalaTestApi.Formatted(kennitala));
    }

    [Fact]
    public async Task ReadsNull_WhenNoKennitalaIsSaved()
    {
        // Arrange
        (string slug, _) = await CreateAthleteAsync();

        // Act
        string? kennitala = await KennitalaTestApi.ReadAsync(_admin, slug);

        // Assert
        kennitala.ShouldBeNull();
    }

    [Fact]
    public async Task ReturnsUnauthorized_WhenCallerIsNotSignedIn()
    {
        // Arrange
        (string slug, string kennitala) = await CreateAthleteAsync();

        // Act
        HttpResponseMessage read = await KennitalaTestApi.GetAsync(_anonymous, slug);
        HttpResponseMessage write = await KennitalaTestApi.PutAsync(_anonymous, slug, kennitala);

        // Assert
        read.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        write.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ReturnsForbidden_WhenCallerIsNeitherAdminNorLinkedUser()
    {
        // Arrange
        (string slug, string kennitala) = await CreateAthleteAsync();
        ClaimTestUser stranger = await CreateUserAsync();

        // Act
        HttpResponseMessage read = await KennitalaTestApi.GetAsync(stranger.Client, slug);
        HttpResponseMessage write = await KennitalaTestApi.PutAsync(stranger.Client, slug, kennitala);

        // Assert
        read.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        write.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await KennitalaTestApi.ReadAsync(_admin, slug)).ShouldBeNull();
    }

    [Fact]
    public async Task ReturnsForbidden_WhenUserOnlyHasWaitingClaim()
    {
        // Arrange
        (string slug, string kennitala) = await CreateAthleteAsync();
        ClaimTestUser user = await CreateUserAsync();
        await AthleteClaimTestApi.RequestClaimAsync(user.Client, slug);

        // Act
        HttpResponseMessage write = await KennitalaTestApi.PutAsync(user.Client, slug, kennitala);

        // Assert
        write.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task LinkedUser_SavesAndReadsKennitala()
    {
        // Arrange
        (string slug, string kennitala) = await CreateAthleteAsync();
        ClaimTestUser user = await CreateUserAsync();
        await AthleteClaimTestApi.LinkAsync(_admin, user, slug);

        // Act
        HttpResponseMessage response = await KennitalaTestApi.PutAsync(user.Client, slug, KennitalaTestApi.Formatted(kennitala));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await KennitalaTestApi.ReadAsync(user.Client, slug)).ShouldBe(KennitalaTestApi.Formatted(kennitala));
    }

    [Fact]
    public async Task LinkedUser_CannotChangeSavedKennitala()
    {
        // Arrange
        (string slug, string kennitala) = await CreateAthleteAsync();
        ClaimTestUser user = await CreateUserAsync();
        await AthleteClaimTestApi.LinkAsync(_admin, user, slug);
        await KennitalaTestApi.SaveAsync(user.Client, slug, kennitala);
        string other = OtherKennitalaWithSameDate(kennitala);

        // Act
        HttpResponseMessage response = await KennitalaTestApi.PutAsync(user.Client, slug, other);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await KennitalaTestApi.ReadAsync(_admin, slug)).ShouldBe(KennitalaTestApi.Formatted(kennitala));
    }

    [Fact]
    public async Task LinkedUser_CannotRemoveSavedKennitala()
    {
        // Arrange
        (string slug, string kennitala) = await CreateAthleteAsync();
        ClaimTestUser user = await CreateUserAsync();
        await AthleteClaimTestApi.LinkAsync(_admin, user, slug);
        await KennitalaTestApi.SaveAsync(user.Client, slug, kennitala);

        // Act
        HttpResponseMessage response = await KennitalaTestApi.PutAsync(user.Client, slug, null);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await KennitalaTestApi.ReadAsync(_admin, slug)).ShouldBe(KennitalaTestApi.Formatted(kennitala));
    }

    [Fact]
    public async Task ClubAdminOfCurrentClub_SavesAndReadsKennitala()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        (string slug, string kennitala) = await CreateAthleteAsync(clubId);
        ClaimTestUser clubAdmin = await CreateUserAsync();
        await ClubAdminTestApi.AppointAsync(_admin, clubAdmin.UserId, clubId);

        // Act
        HttpResponseMessage response = await KennitalaTestApi.PutAsync(clubAdmin.Client, slug, kennitala);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await KennitalaTestApi.ReadAsync(clubAdmin.Client, slug)).ShouldBe(KennitalaTestApi.Formatted(kennitala));
    }

    [Fact]
    public async Task ClubAdminOfCurrentClub_CannotChangeSavedKennitala()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        (string slug, string kennitala) = await CreateAthleteAsync(clubId);
        ClaimTestUser clubAdmin = await CreateUserAsync();
        await ClubAdminTestApi.AppointAsync(_admin, clubAdmin.UserId, clubId);
        await KennitalaTestApi.SaveAsync(clubAdmin.Client, slug, kennitala);

        // Act
        HttpResponseMessage response = await KennitalaTestApi.PutAsync(clubAdmin.Client, slug, OtherKennitalaWithSameDate(kennitala));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ReturnsForbidden_WhenCallerAdministersAnotherClub()
    {
        // Arrange
        int athleteClubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        int otherClubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        (string slug, string kennitala) = await CreateAthleteAsync(athleteClubId);
        ClaimTestUser clubAdmin = await CreateUserAsync();
        await ClubAdminTestApi.AppointAsync(_admin, clubAdmin.UserId, otherClubId);

        // Act
        HttpResponseMessage read = await KennitalaTestApi.GetAsync(clubAdmin.Client, slug);
        HttpResponseMessage write = await KennitalaTestApi.PutAsync(clubAdmin.Client, slug, kennitala);

        // Assert
        read.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        write.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ReturnsForbidden_WhenCallerAdministersAthletesFormerClub()
    {
        // Arrange
        int formerClubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        int currentClubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        (string slug, _) = await CreateAthleteAsync(formerClubId, clubStartDate: new DateOnly(2020, 1, 1));
        HttpResponseMessage moved = await _admin.PostAsJsonAsync(
            $"/athletes/{slug}/clubhistory",
            new AddClubHistoryEntryCommand(currentClubId, new DateOnly(2022, 1, 1), HasBoardExemption: false),
            CancellationToken.None);
        moved.EnsureSuccessStatusCode();
        ClaimTestUser clubAdmin = await CreateUserAsync();
        await ClubAdminTestApi.AppointAsync(_admin, clubAdmin.UserId, formerClubId);

        // Act
        HttpResponseMessage read = await KennitalaTestApi.GetAsync(clubAdmin.Client, slug);

        // Assert
        read.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task GlobalAdmin_ChangesSavedKennitala()
    {
        // Arrange
        (string slug, string kennitala) = await CreateAthleteAsync();
        await KennitalaTestApi.SaveAsync(_admin, slug, kennitala);
        string other = OtherKennitalaWithSameDate(kennitala);

        // Act
        HttpResponseMessage response = await KennitalaTestApi.PutAsync(_admin, slug, other);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await KennitalaTestApi.ReadAsync(_admin, slug)).ShouldBe(KennitalaTestApi.Formatted(other));
    }

    [Fact]
    public async Task GlobalAdmin_RemovesSavedKennitala()
    {
        // Arrange
        (string slug, string kennitala) = await CreateAthleteAsync();
        await KennitalaTestApi.SaveAsync(_admin, slug, kennitala);

        // Act
        HttpResponseMessage response = await KennitalaTestApi.PutAsync(_admin, slug, null);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await KennitalaTestApi.ReadAsync(_admin, slug)).ShouldBeNull();
    }

    [Fact]
    public async Task ReturnsConflict_WhenAnotherAthleteHasKennitala()
    {
        // Arrange
        DateOnly dateOfBirth = KennitalaTestApi.RandomDateOfBirth();
        (string first, string kennitala) = await CreateAthleteAsync(dateOfBirth: dateOfBirth);
        (string second, _) = await CreateAthleteAsync(dateOfBirth: dateOfBirth);
        await KennitalaTestApi.SaveAsync(_admin, first, kennitala);

        // Act
        HttpResponseMessage response = await KennitalaTestApi.PutAsync(_admin, second, kennitala);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await ReadErrorCodeAsync(response)).ShouldBe(ErrorCodes.KennitalaTaken);
        string body = await response.Content.ReadAsStringAsync(CancellationToken.None);
        body.ShouldNotContain(kennitala[..6]);
        (await KennitalaTestApi.ReadAsync(_admin, second)).ShouldBeNull();
    }

    [Fact]
    public async Task ReturnsBadRequest_WhenKennitalaDateDiffersFromDateOfBirth()
    {
        // Arrange
        DateOnly dateOfBirth = KennitalaTestApi.RandomDateOfBirth();
        (string slug, _) = await CreateAthleteAsync(dateOfBirth: dateOfBirth);
        string kennitala = KennitalaTestApi.KennitalaFor(dateOfBirth.AddDays(1));

        // Act
        HttpResponseMessage response = await KennitalaTestApi.PutAsync(_admin, slug, kennitala);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await ReadErrorCodeAsync(response)).ShouldBe(ErrorCodes.KennitalaDateOfBirthMismatch);
        string body = await response.Content.ReadAsStringAsync(CancellationToken.None);
        body.ShouldNotContain(kennitala[..6]);
    }

    [Fact]
    public async Task ReturnsBadRequest_WhenKennitalaFormsNoDate()
    {
        // Arrange
        (string slug, _) = await CreateAthleteAsync();
        const string Company = "5503942389";

        // Act
        HttpResponseMessage response = await KennitalaTestApi.PutAsync(_admin, slug, Company);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await ReadErrorCodeAsync(response)).ShouldBe(ErrorCodes.KennitalaInvalid);
        string body = await response.Content.ReadAsStringAsync(CancellationToken.None);
        body.ShouldNotContain("550394");
    }

    [Fact]
    public async Task ReturnsNotFound_WhenAthleteIsUnknown()
    {
        // Act
        HttpResponseMessage response = await KennitalaTestApi.GetAsync(_admin, "no-such-athlete-kennitala");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task SetsDateOfBirth_WhenAthleteHasNone()
    {
        // Arrange
        DateOnly dateOfBirth = KennitalaTestApi.RandomDateOfBirth();
        (string slug, string kennitala) = await CreateAthleteAsync(dateOfBirth: dateOfBirth);
        await ClearDateOfBirthAsync(slug);

        // Act
        await KennitalaTestApi.SaveAsync(_admin, slug, kennitala);

        // Assert
        AthleteEditDetails? details = await _admin.GetFromJsonAsync<AthleteEditDetails>($"/athletes/{slug}/edit", CancellationToken.None);
        details!.DateOfBirth.ShouldBe(dateOfBirth);
    }

    [Fact]
    public async Task KeepsKennitala_WhenLinkIsUndone()
    {
        // Arrange
        (string slug, string kennitala) = await CreateAthleteAsync();
        ClaimTestUser user = await CreateUserAsync();
        await AthleteClaimTestApi.LinkAsync(_admin, user, slug);
        await KennitalaTestApi.SaveAsync(user.Client, slug, kennitala);

        // Act
        (await AthleteClaimTestApi.PostAsync(user.Client, "/users/me/athlete/undo")).EnsureSuccessStatusCode();

        // Assert
        (await KennitalaTestApi.ReadAsync(_admin, slug)).ShouldBe(KennitalaTestApi.Formatted(kennitala));
        (await KennitalaTestApi.GetAsync(user.Client, slug)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    private static string OtherKennitalaWithSameDate(string kennitala)
    {
        char middle = kennitala[6] == '9' ? '1' : (char)(kennitala[6] + 1);
        return $"{kennitala[..6]}{middle}{kennitala[7..]}";
    }

    private static async Task<string?> ReadErrorCodeAsync(HttpResponseMessage response)
    {
        ErrorResponse? error = await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None);
        return error?.Code;
    }

    private async Task<(string Slug, string Kennitala)> CreateAthleteAsync(
        int? clubId = null,
        DateOnly? dateOfBirth = null,
        DateOnly? clubStartDate = null)
    {
        DateOnly born = dateOfBirth ?? KennitalaTestApi.RandomDateOfBirth();
        CreateAthleteCommandBuilder builder = new CreateAthleteCommandBuilder()
            .WithDateOfBirth(born)
            .WithClubStartDate(clubStartDate);

        if (clubId is not null)
        {
            builder.WithClubId(clubId);
        }

        CreateAthleteCommand command = builder.Build();
        HttpResponseMessage response = await _admin.PostAsJsonAsync("/athletes", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();
        CreateAthleteResponse? created = await response.Content.ReadFromJsonAsync<CreateAthleteResponse>(CancellationToken.None);

        return (created!.Slug, KennitalaTestApi.KennitalaFor(born));
    }

    // Only athletes registered before the API required a date of birth have none.
    private Task ClearDateOfBirthAsync(string slug) =>
        fixture.ExecuteSqlAsync($"UPDATE Athletes SET DateOfBirth = NULL WHERE Slug = {slug}");

    private async Task<ClaimTestUser> CreateUserAsync()
    {
        ClaimTestUser user = await AthleteClaimTestApi.CreateSignedInUserAsync(fixture, _admin);
        _users.Add(user);
        return user;
    }
}
