using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.WebApi.Features.Nominations;
using KRAFT.Results.WebApi.IntegrationTests.Builders;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.IntegrationTests.Features.Athletes.Claims;
using KRAFT.Results.WebApi.IntegrationTests.Features.Clubs.ClubAdmins;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Nominations;

[Collection(nameof(NominationsCollection))]
public sealed class WeighInTests(CollectionFixture fixture) : IAsyncDisposable
{
    private readonly HttpClient _admin = fixture.CreateAuthorizedHttpClient();
    private readonly List<ClaimTestUser> _users = [];

    private static DateOnly Today => NominationTestApi.Today;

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
    public async Task AwaitingWeighIn_ListsRegisteredLiftersWithoutParticipation()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        await NominationTestApi.RegisterInClassAsync(_admin, meet, lifter);

        // Act
        List<AwaitingWeighInLifter> awaiting = await NominationTestApi.ReadAwaitingWeighInAsync(_admin, meet);

        // Assert
        AwaitingWeighInLifter row = awaiting.ShouldHaveSingleItem();
        row.AthleteSlug.ShouldBe(lifter);
        row.AgeCategorySlug.ShouldBe("open");
        row.AgeCategory.ShouldBe("Opinn flokkur");
        row.Club.ShouldNotBe("Ekkert félag");
    }

    [Fact]
    public async Task AwaitingWeighIn_ListsLifterWithoutClubAsEkkertFelag()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        await NominationTestApi.RegisterInClassAsync(_admin, meet, lifter);
        await fixture.ExecuteSqlAsync($"DELETE FROM ClubHistory WHERE AthleteId = (SELECT AthleteId FROM Athletes WHERE Slug = {lifter})");

        // Act
        List<AwaitingWeighInLifter> awaiting = await NominationTestApi.ReadAwaitingWeighInAsync(_admin, meet);

        // Assert
        awaiting.ShouldHaveSingleItem().Club.ShouldBe("Ekkert félag");
    }

    [Fact]
    public async Task AwaitingWeighIn_ListsLiftersByNameInIcelandicOrder()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lastName = Guid.NewGuid().ToString()[..12];
        foreach (string firstName in new[] { "Birna", "Ásta", "Aron" })
        {
            string lifter = await CreateNamedLifterAsync(clubId, firstName, lastName);
            await NominationTestApi.RegisterInClassAsync(_admin, meet, lifter);
        }

        // Act
        List<AwaitingWeighInLifter> awaiting = await NominationTestApi.ReadAwaitingWeighInAsync(_admin, meet);

        // Assert
        awaiting.Select(l => l.Name).ShouldBe([$"Aron {lastName}", $"Ásta {lastName}", $"Birna {lastName}"]);
    }

    [Fact]
    public async Task AwaitingWeighIn_ReturnsNotFound_WhenMeetDoesNotExist()
    {
        // Act
        HttpResponseMessage response = await _admin.GetAsync($"/meets/{Guid.NewGuid():N}/nominations/awaiting-weigh-in", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task AwaitingWeighIn_ReturnsForbidden_ForUserWithoutAdminRole()
    {
        // Arrange
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        ClaimTestUser user = await AthleteClaimTestApi.CreateSignedInUserAsync(fixture, _admin);
        _users.Add(user);

        // Act
        HttpResponseMessage response = await user.Client.GetAsync($"/meets/{meet}/nominations/awaiting-weigh-in", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task AwaitingWeighIn_ReturnsUnauthorized_ForVisitor()
    {
        // Arrange
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        using HttpClient visitor = fixture.Factory!.CreateClient();

        // Act
        HttpResponseMessage response = await visitor.GetAsync($"/meets/{meet}/nominations/awaiting-weigh-in", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task WeighIn_AttachesRegistration_AndLeavesAwaitingList()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        (int nominationId, decimal limit) = await NominationTestApi.RegisterInClassAsync(_admin, meet, lifter);

        // Act
        HttpResponseMessage response = await NominationTestApi.WeighInAsync(_admin, meet, lifter, limit - 1m, "open");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        AddParticipantResponse? added = await response.Content.ReadFromJsonAsync<AddParticipantResponse>(CancellationToken.None);
        Nomination nomination = await NominationTestApi.GetNominationAsync(fixture, nominationId);
        nomination.ParticipationId.ShouldBe(added!.ParticipationId);
        (await NominationTestApi.ReadAwaitingWeighInAsync(_admin, meet)).ShouldBeEmpty();
    }

    [Fact]
    public async Task WeighIn_AcceptsBodyWeightExactlyOnClassLimit()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        (_, decimal limit) = await NominationTestApi.RegisterInClassAsync(_admin, meet, lifter);

        // Act
        HttpResponseMessage response = await NominationTestApi.WeighInAsync(_admin, meet, lifter, limit, "open");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task WeighIn_WithoutAgeCategory_UsesRegisteredAgeCategory()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string junior = await NominationTestApi.CreateLifterAsync(_admin, clubId, new DateOnly(Today.Year - 20, 6, 1));
        (_, decimal limit) = await NominationTestApi.RegisterInClassAsync(_admin, meet, junior);

        // Act
        HttpResponseMessage response = await NominationTestApi.WeighInAsync(_admin, meet, junior, limit - 1m);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        AddParticipantResponse? added = await response.Content.ReadFromJsonAsync<AddParticipantResponse>(CancellationToken.None);
        MeetParticipation participation = await ReadParticipationAsync(meet, added!.ParticipationId);
        participation.AgeCategorySlug.ShouldBe("open");
        participation.RegisteredWeightCategory.ShouldBe(participation.WeightCategory);
    }

    [Theory]
    [InlineData(0, 0.5)]
    [InlineData(1, -3)]
    public async Task WeighIn_ReturnsConflict_WhenBodyWeightIsOutsideRegisteredClass(int classIndex, double offsetFromLightestLimit)
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        NominationCandidateCheck check = await NominationTestApi.CheckAsync(_admin, meet, lifter);
        decimal lightestLimit = decimal.Parse(check.Options.Single(o => o.Slug == "open").WeightCategories[0].Title, System.Globalization.CultureInfo.InvariantCulture);
        (int nominationId, _) = await NominationTestApi.RegisterInClassAsync(_admin, meet, lifter, classIndex);

        // Act
        HttpResponseMessage response = await NominationTestApi.WeighInAsync(_admin, meet, lifter, lightestLimit + (decimal)offsetFromLightestLimit, "open");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await ReadErrorCodeAsync(response)).ShouldBe(ErrorCodes.MeetsOutsideRegisteredWeightClass);
        (await NominationTestApi.GetNominationAsync(fixture, nominationId)).ParticipationId.ShouldBeNull();
        (await ReadParticipationsAsync(meet)).ShouldBeEmpty();
        (await NominationTestApi.ReadAwaitingWeighInAsync(_admin, meet)).ShouldHaveSingleItem().AthleteSlug.ShouldBe(lifter);
    }

    [Fact]
    public async Task WeighIn_OfLifterWithoutRegistration_IsNotLimitedToAClass()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);

        // Act
        HttpResponseMessage response = await NominationTestApi.WeighInAsync(_admin, meet, lifter, 90m, "open");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task SimultaneousWeighIns_CreateOneParticipation()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        (_, decimal limit) = await NominationTestApi.RegisterInClassAsync(_admin, meet, lifter);
        using HttpClient secondAdmin = fixture.CreateAuthorizedHttpClient();

        // Act
        HttpResponseMessage[] responses = await Task.WhenAll(
            NominationTestApi.WeighInAsync(_admin, meet, lifter, limit - 1m, "open"),
            NominationTestApi.WeighInAsync(secondAdmin, meet, lifter, limit - 1m, "open"));

        // Assert
        responses.Select(r => r.StatusCode).Order().ShouldBe([HttpStatusCode.Created, HttpStatusCode.Conflict]);
        (await ReadErrorCodeAsync(responses.Single(r => r.StatusCode == HttpStatusCode.Conflict))).ShouldBe("Meets.AthleteAlreadyRegistered");
        (await ReadParticipationsAsync(meet)).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task UpdateParticipation_ReturnsConflict_WhenBodyWeightLeavesRegisteredClass()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        (_, decimal limit) = await NominationTestApi.RegisterInClassAsync(_admin, meet, lifter);
        int participationId = await WeighInAsync(meet, lifter, limit - 1m);

        // Act
        HttpResponseMessage response = await PatchAsync(meet, participationId, new UpdateParticipationCommand(limit + 0.5m, null));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await ReadErrorCodeAsync(response)).ShouldBe(ErrorCodes.MeetsOutsideRegisteredWeightClass);
        (await ReadParticipationAsync(meet, participationId)).BodyWeight.ShouldBe(limit - 1m);
    }

    [Fact]
    public async Task UpdateParticipation_AcceptsBodyWeightInsideRegisteredClass()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        (_, decimal limit) = await NominationTestApi.RegisterInClassAsync(_admin, meet, lifter);
        int participationId = await WeighInAsync(meet, lifter, limit - 1m);

        // Act
        HttpResponseMessage response = await PatchAsync(meet, participationId, new UpdateParticipationCommand(limit, null));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await ReadParticipationAsync(meet, participationId)).BodyWeight.ShouldBe(limit);
    }

    [Fact]
    public async Task UpdateParticipation_ReturnsConflict_WhenAgeCategoryGivesAnotherClass()
    {
        // Arrange: the lightest junior class is juniors-only, so the open class puts the same body weight in another class.
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string junior = await NominationTestApi.CreateLifterAsync(_admin, clubId, new DateOnly(Today.Year - 20, 6, 1));
        (_, decimal limit) = await NominationTestApi.RegisterInClassAsync(_admin, meet, junior, ageCategorySlug: "junior");
        int participationId = await WeighInAsync(meet, junior, limit - 1m);

        // Act
        HttpResponseMessage response = await PatchAsync(meet, participationId, new UpdateParticipationCommand(limit - 1m, "open"));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await ReadErrorCodeAsync(response)).ShouldBe(ErrorCodes.MeetsOutsideRegisteredWeightClass);
        MeetParticipation participation = await ReadParticipationAsync(meet, participationId);
        participation.WeightCategory.ShouldBe(participation.RegisteredWeightCategory);
    }

    [Fact]
    public async Task RemovingParticipation_PutsLifterBackInAwaitingList()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        (int nominationId, decimal limit) = await NominationTestApi.RegisterInClassAsync(_admin, meet, lifter);
        int participationId = await WeighInAsync(meet, lifter, limit - 1m);
        int meetId = await NominationTestApi.MeetIdAsync(_admin, meet);

        // Act
        (await _admin.DeleteAsync($"/meets/{meetId}/participants/{participationId}", CancellationToken.None)).EnsureSuccessStatusCode();

        // Assert
        (await NominationTestApi.GetNominationAsync(fixture, nominationId)).ParticipationId.ShouldBeNull();
        (await NominationTestApi.ReadAwaitingWeighInAsync(_admin, meet)).ShouldHaveSingleItem().AthleteSlug.ShouldBe(lifter);
    }

    [Fact]
    public async Task Withdraw_ReturnsConflict_WhenRegistrationHasParticipation()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        (int nominationId, decimal limit) = await NominationTestApi.RegisterInClassAsync(_admin, meet, lifter);
        await WeighInAsync(meet, lifter, limit - 1m);

        // Act
        HttpResponseMessage response = await NominationTestApi.DeleteAsync(_admin, meet, nominationId);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await ReadErrorCodeAsync(response)).ShouldBe(ErrorCodes.NominationsHasParticipation);
    }

    [Fact]
    public async Task DidNotCompete_ShowsAfterMeetWithResults_OnRegistrationWithoutParticipation()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        ClaimTestUser clubAdmin = await AthleteClaimTestApi.CreateSignedInUserAsync(fixture, _admin);
        _users.Add(clubAdmin);
        await ClubAdminTestApi.AppointAsync(_admin, clubAdmin.UserId, clubId);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string absent = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        string lifting = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        await NominationTestApi.RegisterInClassAsync(_admin, meet, absent);
        (_, decimal limit) = await NominationTestApi.RegisterInClassAsync(_admin, meet, lifting);
        int participationId = await WeighInAsync(meet, lifting, limit - 1m);
        await NominationTestApi.MoveMeetAsync(_admin, meet, startsInDays: -3);

        // Act
        await RecordAttemptAsync(meet, participationId);

        // Assert
        AllMeetNominations page = await NominationTestApi.ReadAllAsync(_admin, meet);
        page.Registered.Single(r => r.AthleteSlug == absent).Marks.DidNotCompete.ShouldBeTrue();
        page.Registered.Single(r => r.AthleteSlug == lifting).Marks.DidNotCompete.ShouldBeFalse();
        MeetNominations clubPage = await NominationTestApi.ReadAsync(clubAdmin.Client, meet);
        clubPage.Registered.Single(r => r.AthleteSlug == absent).Marks.DidNotCompete.ShouldBeTrue();
    }

    [Fact]
    public async Task DidNotCompete_DoesNotShowAfterMeetWithoutResults()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string absent = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        await NominationTestApi.RegisterInClassAsync(_admin, meet, absent);

        // Act
        await NominationTestApi.MoveMeetAsync(_admin, meet, startsInDays: -3);

        // Assert
        AllMeetNominations page = await NominationTestApi.ReadAllAsync(_admin, meet);
        page.Registered.ShouldHaveSingleItem().Marks.DidNotCompete.ShouldBeFalse();
    }

    [Fact]
    public async Task DidNotCompete_DoesNotShowOnMeetsLastDay()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string absent = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        string lifting = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        await NominationTestApi.RegisterInClassAsync(_admin, meet, absent);
        (_, decimal limit) = await NominationTestApi.RegisterInClassAsync(_admin, meet, lifting);
        int participationId = await WeighInAsync(meet, lifting, limit - 1m);
        await NominationTestApi.MoveMeetAsync(_admin, meet, startsInDays: 0);

        // Act
        await RecordAttemptAsync(meet, participationId);

        // Assert
        AllMeetNominations page = await NominationTestApi.ReadAllAsync(_admin, meet);
        page.Registered.Single(r => r.AthleteSlug == absent).Marks.DidNotCompete.ShouldBeFalse();
    }

    private static async Task<string?> ReadErrorCodeAsync(HttpResponseMessage response)
    {
        using JsonDocument body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(CancellationToken.None));
        return body.RootElement.TryGetProperty("code", out JsonElement code) ? code.GetString() : null;
    }

    private async Task<string> CreateNamedLifterAsync(int clubId, string firstName, string lastName)
    {
        CreateAthleteCommand command = new CreateAthleteCommandBuilder()
            .WithFirstName(firstName)
            .WithLastName(lastName)
            .WithDateOfBirth(NominationTestApi.AdultDateOfBirth())
            .WithClubId(clubId)
            .WithClubStartDate(Today.AddYears(-1))
            .Build();
        HttpResponseMessage response = await _admin.PostAsJsonAsync("/athletes", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        List<AthleteSummary>? athletes = await _admin.GetFromJsonAsync<List<AthleteSummary>>("/athletes", CancellationToken.None);
        return athletes!.First(a => a.Name == $"{firstName} {lastName}").Slug!;
    }

    private async Task<int> WeighInAsync(string meet, string lifter, decimal bodyWeight)
    {
        HttpResponseMessage response = await NominationTestApi.WeighInAsync(_admin, meet, lifter, bodyWeight);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<AddParticipantResponse>(CancellationToken.None))!.ParticipationId;
    }

    private async Task<HttpResponseMessage> PatchAsync(string meet, int participationId, UpdateParticipationCommand command)
    {
        int meetId = await NominationTestApi.MeetIdAsync(_admin, meet);
        return await _admin.PatchAsJsonAsync($"/meets/{meetId}/participations/{participationId}", command, CancellationToken.None);
    }

    private async Task<MeetParticipation> ReadParticipationAsync(string meet, int participationId)
    {
        int meetId = await NominationTestApi.MeetIdAsync(_admin, meet);
        return (await _admin.GetFromJsonAsync<MeetParticipation>($"/meets/{meetId}/participations/{participationId}", CancellationToken.None))!;
    }

    private async Task<List<MeetParticipation>> ReadParticipationsAsync(string meet) =>
        (await _admin.GetFromJsonAsync<List<MeetParticipation>>($"/meets/{meet}/participations", CancellationToken.None))!;

    private async Task RecordAttemptAsync(string meet, int participationId)
    {
        int meetId = await NominationTestApi.MeetIdAsync(_admin, meet);
        RecordAttemptCommand command = new RecordAttemptCommandBuilder().WithWeight(100m).WithGood(true).Build();
        HttpResponseMessage response = await _admin.PutAsJsonAsync(
            $"/meets/{meetId}/participants/{participationId}/attempts/{(int)Discipline.Squat}/1",
            command,
            CancellationToken.None);
        response.EnsureSuccessStatusCode();
    }
}
