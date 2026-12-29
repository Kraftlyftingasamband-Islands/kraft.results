using System.Net;
using System.Net.Http.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.WebApi.IntegrationTests.Builders;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.IntegrationTests.Features.Athletes.Claims;
using KRAFT.Results.WebApi.IntegrationTests.Features.Clubs.ClubAdmins;
using KRAFT.Results.WebApi.IntegrationTests.Features.Nominations;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Meets;

// A group cannot be removed from a meet while lifters are in it (DOMAIN.md § Meet age groups).
[Collection(nameof(NominationsCollection))]
public sealed class AgeGroupInUseTests(CollectionFixture fixture) : IAsyncDisposable
{
    private const int StartsInDays = 30;
    private const MeetAgeGroups JuniorsAndOpen = MeetAgeGroups.Juniors | MeetAgeGroups.Open;
    private const MeetAgeGroups AllGroups = MeetAgeGroups.Juniors | MeetAgeGroups.Open | MeetAgeGroups.Masters;

    private readonly HttpClient _admin = fixture.CreateAuthorizedHttpClient();
    private readonly List<ClaimTestUser> _users = [];

    private static int MeetYear => NominationTestApi.Today.AddDays(StartsInDays).Year;

    public ValueTask DisposeAsync()
    {
        _admin.Dispose();

        foreach (ClaimTestUser user in _users)
        {
            user.Client.Dispose();
        }

        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task RefusesAndChangesNothing_WhenARegistrationIsInTheRemovedGroup()
    {
        // Arrange
        string meet = await CreateMeetAsync(JuniorsAndOpen);
        await NominationTestApi.RegisterInClassAsync(_admin, meet, await CreateLifterAsync(BornAtAge(20)), ageCategorySlug: "junior");
        MeetDetails before = await ReadMeetAsync(meet);

        // Act
        HttpResponseMessage response = await UpdateAsync(meet, MeetAgeGroups.Open, title: $"Renamed {Guid.NewGuid():N}");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        AgeGroupInUseResponse body = await ReadRefusalAsync(response);
        body.Code.ShouldBe(ErrorCodes.MeetsAgeGroupInUse);
        body.Description.ShouldNotBeNullOrWhiteSpace();
        body.Groups.ShouldBe([new AgeGroupInUse(MeetAgeGroups.Juniors, 1)]);
        MeetDetails after = await ReadMeetAsync(meet);
        after.AgeGroups.ShouldBe(JuniorsAndOpen);
        after.Title.ShouldBe(before.Title);
    }

    [Fact]
    public async Task Refuses_WhenAParticipationWithoutRegistrationIsInTheRemovedGroup()
    {
        // Arrange
        string meet = await CreateMeetAsync(JuniorsAndOpen);
        (await NominationTestApi.WeighInAsync(_admin, meet, await CreateLifterAsync(BornAtAge(20)), 70m, "junior")).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await UpdateAsync(meet, MeetAgeGroups.Open);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await ReadRefusalAsync(response)).Groups.ShouldBe([new AgeGroupInUse(MeetAgeGroups.Juniors, 1)]);
        (await ReadMeetAsync(meet)).AgeGroups.ShouldBe(JuniorsAndOpen);
    }

    [Fact]
    public async Task CountsTheLifterOnce_WhenTheRegistrationHasAParticipation()
    {
        // Arrange
        string meet = await CreateMeetAsync(JuniorsAndOpen);
        string lifter = await CreateLifterAsync(BornAtAge(20));
        (_, decimal limit) = await NominationTestApi.RegisterInClassAsync(_admin, meet, lifter, classIndex: 2, ageCategorySlug: "junior");
        (await NominationTestApi.WeighInAsync(_admin, meet, lifter, limit - 1m)).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await UpdateAsync(meet, MeetAgeGroups.Open);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await ReadRefusalAsync(response)).Groups.ShouldBe([new AgeGroupInUse(MeetAgeGroups.Juniors, 1)]);
    }

    [Fact]
    public async Task Saves_WhenOnlyTheRegistrationOfAParticipationCorrectedToAnotherGroupIsInTheRemovedGroup()
    {
        // Arrange
        string meet = await CreateMeetAsync(JuniorsAndOpen);
        await RegisterJuniorCorrectedToOpenAsync(meet);

        // Act
        HttpResponseMessage response = await UpdateAsync(meet, MeetAgeGroups.Open);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await ReadMeetAsync(meet)).AgeGroups.ShouldBe(MeetAgeGroups.Open);
    }

    [Fact]
    public async Task Refuses_WhenAParticipationCorrectedToAnotherGroupIsInTheRemovedGroup()
    {
        // Arrange
        string meet = await CreateMeetAsync(JuniorsAndOpen);
        await RegisterJuniorCorrectedToOpenAsync(meet);

        // Act
        HttpResponseMessage response = await UpdateAsync(meet, MeetAgeGroups.Juniors);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await ReadRefusalAsync(response)).Groups.ShouldBe([new AgeGroupInUse(MeetAgeGroups.Open, 1)]);
    }

    [Fact]
    public async Task Saves_WhenOnlyAWaitingRequestIsInTheRemovedGroup()
    {
        // Arrange
        string meet = await CreateMeetAsync(JuniorsAndOpen, opensInDays: -1);
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string athlete = await NominationTestApi.CreateLifterAsync(_admin, clubId, BornAtAge(20));
        ClaimTestUser lifter = await AthleteClaimTestApi.CreateSignedInUserAsync(fixture, _admin);
        _users.Add(lifter);
        await AthleteClaimTestApi.LinkAsync(_admin, lifter, athlete);
        int weightCategoryId = await NominationTestApi.AdminOfferedWeightCategoryIdAsync(_admin, meet, athlete, "junior");
        HttpResponseMessage requested = await lifter.Client.PostAsJsonAsync(
            $"/meets/{meet}/nominations/requests",
            new RequestNominationCommand("junior", weightCategoryId),
            CancellationToken.None);
        requested.StatusCode.ShouldBe(HttpStatusCode.Created);

        // Act
        HttpResponseMessage response = await UpdateAsync(meet, MeetAgeGroups.Open);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await ReadMeetAsync(meet)).AgeGroups.ShouldBe(MeetAgeGroups.Open);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Saves_WhenOnlyAWithdrawnOrRemovedRegistrationIsInTheRemovedGroup(bool removedByKraft)
    {
        // Arrange
        string meet = await CreateMeetAsync(JuniorsAndOpen);
        (int nominationId, _) = await NominationTestApi.RegisterInClassAsync(_admin, meet, await CreateLifterAsync(BornAtAge(20)), ageCategorySlug: "junior");
        HttpResponseMessage ended = removedByKraft
            ? await NominationTestApi.RemoveAsync(_admin, meet, nominationId, "Rangt skráður")
            : await NominationTestApi.DeleteAsync(_admin, meet, nominationId);
        ended.EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await UpdateAsync(meet, MeetAgeGroups.Open);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await ReadMeetAsync(meet)).AgeGroups.ShouldBe(MeetAgeGroups.Open);
    }

    [Fact]
    public async Task ListsEachRemovedGroupInUseWithItsCount_WhenTwoGroupsAreRemovedAtOnce()
    {
        // Arrange
        string meet = await CreateMeetAsync(AllGroups);
        await NominationTestApi.RegisterInClassAsync(_admin, meet, await CreateLifterAsync(BornAtAge(20)), ageCategorySlug: "junior");
        await NominationTestApi.RegisterInClassAsync(_admin, meet, await CreateLifterAsync(BornAtAge(45)), ageCategorySlug: "masters1");
        (await NominationTestApi.WeighInAsync(_admin, meet, await CreateLifterAsync(BornAtAge(50)), 70m)).EnsureSuccessStatusCode();
        await NominationTestApi.RegisterInClassAsync(_admin, meet, await CreateLifterAsync(BornAtAge(30)));

        // Act
        HttpResponseMessage response = await UpdateAsync(meet, MeetAgeGroups.Open);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await ReadRefusalAsync(response)).Groups.ShouldBe([new AgeGroupInUse(MeetAgeGroups.Juniors, 1), new AgeGroupInUse(MeetAgeGroups.Masters, 2)]);
        (await ReadMeetAsync(meet)).AgeGroups.ShouldBe(AllGroups);
    }

    [Fact]
    public async Task Saves_WhenAGroupIsAddedAndAGroupNoLifterIsInIsRemoved()
    {
        // Arrange
        string meet = await CreateMeetAsync(JuniorsAndOpen);
        await NominationTestApi.RegisterInClassAsync(_admin, meet, await CreateLifterAsync(BornAtAge(30)));

        // Act
        HttpResponseMessage response = await UpdateAsync(meet, MeetAgeGroups.Open | MeetAgeGroups.Masters);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await ReadMeetAsync(meet)).AgeGroups.ShouldBe(MeetAgeGroups.Open | MeetAgeGroups.Masters);
    }

    private static DateOnly BornAtAge(int age) => new(MeetYear - age, 6, 1);

    private static async Task<AgeGroupInUseResponse> ReadRefusalAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<AgeGroupInUseResponse>(CancellationToken.None)).ShouldNotBeNull();

    private Task<string> CreateMeetAsync(MeetAgeGroups groups, int? opensInDays = -1) =>
        NominationTestApi.CreateMeetAsync(_admin, startsInDays: StartsInDays, opensInDays: opensInDays, ageGroups: groups);

    private async Task<string> CreateLifterAsync(DateOnly dateOfBirth)
    {
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        return await NominationTestApi.CreateLifterAsync(_admin, clubId, dateOfBirth);
    }

    // Registered as a junior, weighed in, then corrected to open; the registration still says junior.
    private async Task RegisterJuniorCorrectedToOpenAsync(string meet)
    {
        string lifter = await CreateLifterAsync(BornAtAge(20));
        (_, decimal limit) = await NominationTestApi.RegisterInClassAsync(_admin, meet, lifter, classIndex: 2, ageCategorySlug: "junior");
        HttpResponseMessage weighedIn = await NominationTestApi.WeighInAsync(_admin, meet, lifter, limit - 1m);
        weighedIn.EnsureSuccessStatusCode();
        int participationId = (await weighedIn.Content.ReadFromJsonAsync<AddParticipantResponse>(CancellationToken.None))!.ParticipationId;
        int meetId = await NominationTestApi.MeetIdAsync(_admin, meet);
        HttpResponseMessage corrected = await _admin.PatchAsJsonAsync(
            $"/meets/{meetId}/participations/{participationId}",
            new UpdateParticipationCommand(limit - 1m, "open"),
            CancellationToken.None);
        corrected.EnsureSuccessStatusCode();
    }

    private async Task<MeetDetails> ReadMeetAsync(string meetSlug) =>
        (await _admin.GetFromJsonAsync<MeetDetails>($"/meets/{meetSlug}", CancellationToken.None))!;

    private async Task<HttpResponseMessage> UpdateAsync(string meetSlug, MeetAgeGroups groups, string? title = null)
    {
        MeetDetails meet = await ReadMeetAsync(meetSlug);
        UpdateMeetCommand command = new UpdateMeetCommandBuilder()
            .WithTitle(title ?? meet.Title)
            .WithStartDate(meet.StartDate)
            .WithRegistrationOpensOn(meet.RegistrationOpensOn)
            .WithAgeGroups(groups)
            .Build();

        return await _admin.PutAsJsonAsync($"/meets/{meetSlug}", command, CancellationToken.None);
    }
}
