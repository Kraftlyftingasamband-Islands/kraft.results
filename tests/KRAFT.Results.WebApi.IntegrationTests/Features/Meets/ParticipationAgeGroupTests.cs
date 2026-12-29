using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.WebApi.Features.Participations;
using KRAFT.Results.WebApi.IntegrationTests.Builders;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.IntegrationTests.Features.Clubs.ClubAdmins;
using KRAFT.Results.WebApi.IntegrationTests.Features.Nominations;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Meets;

// A lifter is added to and corrected at a meet only in the categories its age groups cover (DOMAIN.md § Meet age groups).
[Collection(nameof(NominationsCollection))]
public sealed class ParticipationAgeGroupTests(CollectionFixture fixture) : IAsyncDisposable
{
    private const int StartsInDays = 30;

    private readonly HttpClient _admin = fixture.CreateAuthorizedHttpClient();

    private static int MeetYear => NominationTestApi.Today.AddDays(StartsInDays).Year;

    public ValueTask DisposeAsync()
    {
        _admin.Dispose();
        return ValueTask.CompletedTask;
    }

    [Theory]
    [InlineData(MeetAgeGroups.Open, "open")]
    [InlineData(MeetAgeGroups.Juniors | MeetAgeGroups.Open, "subjunior")]
    [InlineData(MeetAgeGroups.Juniors, "subjunior")]
    public async Task StoresMostSpecificAllowedCategory_For17YearOldWithoutCategoryOrRegistration(MeetAgeGroups groups, string expected)
    {
        // Arrange
        string meet = await CreateMeetAsync(groups);
        string lifter = await CreateLifterAsync(BornAtAge(17));

        // Act
        HttpResponseMessage response = await NominationTestApi.WeighInAsync(_admin, meet, lifter, 70m);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await ReadStoredAgeCategoryAsync(meet)).ShouldBe(expected);
    }

    [Theory]
    [InlineData(MeetAgeGroups.Masters, 45, "masters1")]
    [InlineData(MeetAgeGroups.Juniors, 17, "junior")]
    [InlineData(MeetAgeGroups.Open, 45, "open")]
    public async Task StoresGivenCategory_WhenMeetGroupsCoverIt(MeetAgeGroups groups, int age, string ageCategorySlug)
    {
        // Arrange
        string meet = await CreateMeetAsync(groups);
        string lifter = await CreateLifterAsync(BornAtAge(age));

        // Act
        HttpResponseMessage response = await NominationTestApi.WeighInAsync(_admin, meet, lifter, 70m, ageCategorySlug);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await ReadStoredAgeCategoryAsync(meet)).ShouldBe(ageCategorySlug);
    }

    [Theory]
    [InlineData(MeetAgeGroups.Masters, 45, "open")]
    [InlineData(MeetAgeGroups.Juniors, 17, "open")]
    [InlineData(MeetAgeGroups.Open, 17, "junior")]
    [InlineData(MeetAgeGroups.Open, 30, "masters1")]
    public async Task ReturnsBadRequestAndStoresNothing_WhenGivenCategoryIsNotAllowed(MeetAgeGroups groups, int age, string ageCategorySlug)
    {
        // Arrange
        string meet = await CreateMeetAsync(groups);
        string lifter = await CreateLifterAsync(BornAtAge(age));

        // Act
        HttpResponseMessage response = await NominationTestApi.WeighInAsync(_admin, meet, lifter, 70m, ageCategorySlug);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await ReadErrorCodeAsync(response)).ShouldBe(ErrorCodes.MeetsAgeCategoryNotEligible);
        (await ReadParticipationsAsync(meet)).ShouldBeEmpty();
    }

    [Fact]
    public async Task ReturnsNotFound_WhenGivenCategoryIsUnknown()
    {
        // Arrange
        string meet = await CreateMeetAsync(MeetAgeGroups.Open);
        string lifter = await CreateLifterAsync(BornAtAge(30));

        // Act
        HttpResponseMessage response = await NominationTestApi.WeighInAsync(_admin, meet, lifter, 70m, "no-such-category");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await ReadErrorCodeAsync(response)).ShouldBe("Meets.AgeCategoryNotFound");
        (await ReadParticipationsAsync(meet)).ShouldBeEmpty();
    }

    [Theory]
    [InlineData(MeetAgeGroups.Masters, 30)]
    [InlineData(MeetAgeGroups.Juniors, 30)]
    [InlineData(MeetAgeGroups.Juniors | MeetAgeGroups.Masters, 30)]
    public async Task ReturnsConflictAndStoresNothing_WhenNoCategoryIsAllowed(MeetAgeGroups groups, int age)
    {
        // Arrange
        string meet = await CreateMeetAsync(groups);
        string lifter = await CreateLifterAsync(BornAtAge(age));

        // Act
        HttpResponseMessage response = await NominationTestApi.WeighInAsync(_admin, meet, lifter, 70m);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await ReadErrorCodeAsync(response)).ShouldBe(ErrorCodes.MeetsAgeGroupNotOffered);
        (await ReadParticipationsAsync(meet)).ShouldBeEmpty();
    }

    [Theory]
    [InlineData(MeetAgeGroups.Masters)]
    [InlineData(MeetAgeGroups.Juniors)]
    public async Task ReturnsConflictAndStoresNothing_WhenDateOfBirthIsMissingAtMeetWithoutOpen(MeetAgeGroups groups)
    {
        // Arrange
        string meet = await CreateMeetAsync(groups);
        string lifter = await CreateLifterWithoutDateOfBirthAsync();

        // Act
        HttpResponseMessage response = await NominationTestApi.WeighInAsync(_admin, meet, lifter, 70m);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await ReadErrorCodeAsync(response)).ShouldBe(ErrorCodes.MeetsDateOfBirthMissing);
        (await ReadParticipationsAsync(meet)).ShouldBeEmpty();
    }

    [Fact]
    public async Task StoresOpen_WhenDateOfBirthIsMissingAtMeetWithOpen()
    {
        // Arrange
        string meet = await CreateMeetAsync(MeetAgeGroups.Open | MeetAgeGroups.Masters);
        string lifter = await CreateLifterWithoutDateOfBirthAsync();

        // Act
        HttpResponseMessage response = await NominationTestApi.WeighInAsync(_admin, meet, lifter, 70m);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await ReadStoredAgeCategoryAsync(meet)).ShouldBe("open");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("junior")]
    public async Task StoresRegisteredCategory_WhenMeetGroupsNoLongerCoverIt(string? ageCategorySlug)
    {
        // Arrange
        string meet = await NominationTestApi.CreateMeetAsync(_admin, ageGroups: MeetAgeGroups.Juniors | MeetAgeGroups.Open);
        string lifter = await CreateLifterAsync(BornAtAge(20));
        (_, decimal limit) = await NominationTestApi.RegisterInClassAsync(_admin, meet, lifter, ageCategorySlug: "junior");
        await SetAgeGroupsAsync(meet, MeetAgeGroups.Open);

        // Act
        HttpResponseMessage response = await NominationTestApi.WeighInAsync(_admin, meet, lifter, limit - 1m, ageCategorySlug);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await ReadStoredAgeCategoryAsync(meet)).ShouldBe("junior");
    }

    [Theory]
    [InlineData(MeetAgeGroups.Masters, 45, "masters1", "open")]
    [InlineData(MeetAgeGroups.Juniors, 17, "subjunior", "open")]
    [InlineData(MeetAgeGroups.Open, 17, "open", "junior")]
    public async Task Correction_ReturnsBadRequestAndChangesNothing_WhenCategoryIsOutsideMeetGroups(MeetAgeGroups groups, int age, string stored, string requested)
    {
        // Arrange
        string meet = await CreateMeetAsync(groups);
        int participationId = await AddAsync(meet, await CreateLifterAsync(BornAtAge(age)));
        int meetId = await NominationTestApi.MeetIdAsync(_admin, meet);

        // Act
        HttpResponseMessage response = await _admin.PatchAsJsonAsync(
            $"/meets/{meetId}/participations/{participationId}",
            new UpdateParticipationCommand(70m, requested),
            CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await ReadErrorCodeAsync(response)).ShouldBe(ErrorCodes.MeetsAgeCategoryNotEligible);
        (await ReadStoredAgeCategoryAsync(meet)).ShouldBe(stored);
    }

    [Theory]
    [InlineData(MeetAgeGroups.Masters, 45, "open")]
    [InlineData(MeetAgeGroups.Juniors, 17, "open")]
    [InlineData(MeetAgeGroups.Open, 17, "junior")]
    public async Task WeightClassPreview_ReturnsBadRequest_WhenCategoryIsOutsideMeetGroups(MeetAgeGroups groups, int age, string requested)
    {
        // Arrange
        string meet = await CreateMeetAsync(groups);
        int participationId = await AddAsync(meet, await CreateLifterAsync(BornAtAge(age)));
        int meetId = await NominationTestApi.MeetIdAsync(_admin, meet);

        // Act
        HttpResponseMessage response = await _admin.GetAsync(
            $"/meets/{meetId}/participations/{participationId}/weight-category?bodyWeight=70&ageCategorySlug={requested}",
            CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await ReadErrorCodeAsync(response)).ShouldBe(ErrorCodes.MeetsAgeCategoryNotEligible);
    }

    [Fact]
    public async Task Correction_KeepsStoredCategoryOutsideMeetGroups_WhenOnlyBodyWeightChanges()
    {
        // Arrange
        string meet = await CreateMeetAsync(MeetAgeGroups.Juniors | MeetAgeGroups.Open);
        int participationId = await AddAsync(meet, await CreateLifterAsync(BornAtAge(20)), "junior");
        await SetAgeGroupsAsync(meet, MeetAgeGroups.Open);
        int meetId = await NominationTestApi.MeetIdAsync(_admin, meet);

        // Act
        HttpResponseMessage response = await _admin.PatchAsJsonAsync(
            $"/meets/{meetId}/participations/{participationId}",
            new UpdateParticipationCommand(71m, "junior"),
            CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await ReadStoredAgeCategoryAsync(meet)).ShouldBe("junior");
        (await ReadSingleParticipationAsync(meet)).BodyWeight.ShouldBe(71m);
    }

    [Theory]
    [InlineData(MeetAgeGroups.Masters, 45, new[] { "masters1" })]
    [InlineData(MeetAgeGroups.Juniors, 17, new[] { "subjunior", "junior" })]
    [InlineData(MeetAgeGroups.Open, 17, new[] { "open" })]
    public async Task Reads_OfferOnlyAllowedCategories(MeetAgeGroups groups, int age, string[] expected)
    {
        // Arrange
        string meet = await CreateMeetAsync(groups);
        int participationId = await AddAsync(meet, await CreateLifterAsync(BornAtAge(age)));
        int meetId = await NominationTestApi.MeetIdAsync(_admin, meet);

        // Act
        MeetParticipation fromList = await ReadSingleParticipationAsync(meet);
        MeetParticipation? single = await _admin.GetFromJsonAsync<MeetParticipation>(
            $"/meets/{meetId}/participations/{participationId}", CancellationToken.None);

        // Assert
        fromList.EligibleAgeCategorySlugs.ShouldBe(expected);
        single!.EligibleAgeCategorySlugs.ShouldBe(expected);
    }

    [Theory]
    [InlineData(MeetAgeGroups.Masters, 45, new[] { "masters1" })]
    [InlineData(MeetAgeGroups.Masters, 30, new string[0])]
    [InlineData(MeetAgeGroups.Juniors, 17, new[] { "subjunior", "junior" })]
    [InlineData(MeetAgeGroups.Open, 17, new[] { "open" })]
    public async Task AthleteSearch_WithMeet_OffersOnlyAllowedCategories(MeetAgeGroups groups, int age, string[] expected)
    {
        // Arrange
        string meet = await CreateMeetAsync(groups);
        string firstName = $"Agegroup{Guid.NewGuid():N}"[..20];
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        await NominationTestApi.CreateLifterAsync(_admin, clubId, BornAtAge(age), clubStartDate: NominationTestApi.Today.AddYears(-1), firstName: firstName);

        // Act
        HttpResponseMessage response = await _admin.GetAsync($"/athletes?search={firstName}&meet={meet}", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        List<AthleteSummary>? athletes = await response.Content.ReadFromJsonAsync<List<AthleteSummary>>(CancellationToken.None);
        athletes.ShouldHaveSingleItem().EligibleAgeCategorySlugs.ShouldBe(expected);
    }

    [Fact]
    public async Task AthleteSearch_WithMeet_GivesClubOnMeetDate()
    {
        // Arrange
        string meet = await NominationTestApi.CreateMeetAsync(_admin, startsInDays: -800, opensInDays: null, ageGroups: MeetAgeGroups.Open);
        string firstName = $"Clubday{Guid.NewGuid():N}"[..20];
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        await NominationTestApi.CreateLifterAsync(_admin, clubId, BornAtAge(30), clubStartDate: NominationTestApi.Today.AddYears(-1), firstName: firstName);

        // Act
        List<AthleteSummary>? withMeet = await _admin.GetFromJsonAsync<List<AthleteSummary>>($"/athletes?search={firstName}&meet={meet}", CancellationToken.None);
        List<AthleteSummary>? today = await _admin.GetFromJsonAsync<List<AthleteSummary>>($"/athletes?search={firstName}", CancellationToken.None);

        // Assert
        withMeet.ShouldHaveSingleItem().Club.ShouldBeNull();
        today.ShouldHaveSingleItem().Club.ShouldNotBeNull();
    }

    [Fact]
    public async Task AthleteSearch_ReturnsNotFound_WhenMeetIsUnknown()
    {
        // Act
        HttpResponseMessage response = await _admin.GetAsync("/athletes?search=a&meet=no-such-meet", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    private static DateOnly BornAtAge(int age) => new(MeetYear - age, 6, 1);

    private static async Task<string?> ReadErrorCodeAsync(HttpResponseMessage response)
    {
        using JsonDocument body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(CancellationToken.None));
        return body.RootElement.TryGetProperty("code", out JsonElement code) ? code.GetString() : null;
    }

    private Task<string> CreateMeetAsync(MeetAgeGroups groups) =>
        NominationTestApi.CreateMeetAsync(_admin, startsInDays: StartsInDays, opensInDays: null, ageGroups: groups);

    private async Task<string> CreateLifterAsync(DateOnly dateOfBirth)
    {
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        return await NominationTestApi.CreateLifterAsync(_admin, clubId, dateOfBirth);
    }

    // The API requires a date of birth; only athletes registered before that rule have none.
    private async Task<string> CreateLifterWithoutDateOfBirthAsync()
    {
        string slug = await CreateLifterAsync(BornAtAge(30));
        await fixture.ExecuteSqlAsync($"UPDATE Athletes SET DateOfBirth = NULL WHERE Slug = {slug}");
        return slug;
    }

    private async Task<int> AddAsync(string meet, string lifter, string? ageCategorySlug = null)
    {
        HttpResponseMessage response = await NominationTestApi.WeighInAsync(_admin, meet, lifter, 70m, ageCategorySlug);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<AddParticipantResponse>(CancellationToken.None))!.ParticipationId;
    }

    private async Task SetAgeGroupsAsync(string meetSlug, MeetAgeGroups groups)
    {
        MeetDetails meet = (await _admin.GetFromJsonAsync<MeetDetails>($"/meets/{meetSlug}", CancellationToken.None))!;
        UpdateMeetCommand command = new UpdateMeetCommandBuilder()
            .WithTitle(meet.Title)
            .WithStartDate(meet.StartDate)
            .WithRegistrationOpensOn(meet.RegistrationOpensOn)
            .WithAgeGroups(groups)
            .Build();

        HttpResponseMessage response = await _admin.PutAsJsonAsync($"/meets/{meetSlug}", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();
    }

    private async Task<List<MeetParticipation>> ReadParticipationsAsync(string meetSlug) =>
        (await _admin.GetFromJsonAsync<List<MeetParticipation>>($"/meets/{meetSlug}/participations", CancellationToken.None))!;

    // The reads show a category only when it has a short title, which the seeded age categories other than open lack.
    private async Task<string?> ReadStoredAgeCategoryAsync(string meetSlug)
    {
        int meetId = await NominationTestApi.MeetIdAsync(_admin, meetSlug);
        await using AsyncServiceScope scope = fixture.Factory!.Services.CreateAsyncScope();
        ResultsDbContext dbContext = scope.ServiceProvider.GetRequiredService<ResultsDbContext>();
        return await dbContext.Set<Participation>()
            .Where(p => p.MeetId == meetId)
            .Select(p => p.AgeCategory.Slug)
            .SingleAsync(CancellationToken.None);
    }

    private async Task<MeetParticipation> ReadSingleParticipationAsync(string meetSlug) =>
        (await ReadParticipationsAsync(meetSlug)).ShouldHaveSingleItem();
}
