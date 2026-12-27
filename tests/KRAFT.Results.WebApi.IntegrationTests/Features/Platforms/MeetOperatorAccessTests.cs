using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.Contracts.Users;
using KRAFT.Results.Tests.Shared;
using KRAFT.Results.WebApi.IntegrationTests.Builders;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.IntegrationTests.Features.Clubs.ClubAdmins;
using KRAFT.Results.WebApi.IntegrationTests.Features.Nominations;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Platforms;

[Collection(nameof(NominationsCollection))]
public sealed class MeetOperatorAccessTests(CollectionFixture fixture) : IAsyncLifetime
{
    private readonly HttpClient _admin = fixture.CreateAuthorizedHttpClient();
    private readonly HttpClient _operator = fixture.Factory!.CreateClient();

    private static DateOnly Today => NominationTestApi.Today;

    // Signs in as the seeded meet operator, so the role reaches the API in a real login token.
    public async ValueTask InitializeAsync()
    {
        HttpResponseMessage login = await _operator.PostAsJsonAsync(
            "/users/login",
            new LoginCommand(TestSeedConstants.MeetOperatorUser.Username, TestSeedConstants.MeetOperatorUser.Password),
            CancellationToken.None);
        login.EnsureSuccessStatusCode();
        AuthenticatedResponse? token = await login.Content.ReadFromJsonAsync<AuthenticatedResponse>(CancellationToken.None);
        _operator.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token!.AccessToken);
    }

    public ValueTask DisposeAsync()
    {
        _admin.Dispose();
        _operator.Dispose();
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task AwaitingWeighIn_ListsRegisteredLifters_ForMeetOperatorBeforeMeetEnds()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        await NominationTestApi.RegisterInClassAsync(_admin, meet, lifter);

        // Act
        List<AwaitingWeighInLifter> awaiting = await NominationTestApi.ReadAwaitingWeighInAsync(_operator, meet);

        // Assert
        awaiting.ShouldHaveSingleItem().AthleteSlug.ShouldBe(lifter);
    }

    [Fact]
    public async Task AwaitingWeighIn_ReturnsOk_ForMeetOperatorOnLastDayOfMeet()
    {
        // Arrange
        string meet = await NominationTestApi.CreateMeetAsync(_admin, startsInDays: 0, opensInDays: null);

        // Act
        HttpResponseMessage response = await _operator.GetAsync($"/meets/{meet}/nominations/awaiting-weigh-in", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task AwaitingWeighIn_ReturnsMeetEnded_ForMeetOperatorAfterLastDay()
    {
        // Arrange
        string meet = await NominationTestApi.CreateMeetAsync(_admin, startsInDays: -1, opensInDays: null);

        // Act
        HttpResponseMessage response = await _operator.GetAsync($"/meets/{meet}/nominations/awaiting-weigh-in", CancellationToken.None);

        // Assert
        await ShouldBeForbiddenAsync(response, "MeetOperators.MeetEnded");
    }

    [Fact]
    public async Task AwaitingWeighIn_ReturnsOk_ForAdminAfterLastDay()
    {
        // Arrange
        string meet = await NominationTestApi.CreateMeetAsync(_admin, startsInDays: -1, opensInDays: null);

        // Act
        HttpResponseMessage response = await _admin.GetAsync($"/meets/{meet}/nominations/awaiting-weigh-in", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task AwaitingWeighIn_ReturnsNotFound_ForMeetOperatorWhenMeetDoesNotExist()
    {
        // Act
        HttpResponseMessage response = await _operator.GetAsync($"/meets/{Guid.NewGuid():N}/nominations/awaiting-weigh-in", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task AddParticipant_WeighsInRegisteredLifter_ForMeetOperator()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        (_, decimal limit) = await NominationTestApi.RegisterInClassAsync(_admin, meet, lifter);

        // Act
        HttpResponseMessage response = await WeighInAsOperatorAsync(meet, lifter, limit - 1m);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        List<AwaitingWeighInLifter> awaiting = await NominationTestApi.ReadAwaitingWeighInAsync(_admin, meet);
        awaiting.ShouldBeEmpty();
    }

    [Fact]
    public async Task AddParticipant_ReturnsForbidden_ForMeetOperatorWhenLifterIsNotRegistered()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);

        // Act
        HttpResponseMessage response = await WeighInAsOperatorAsync(meet, lifter, 80m);

        // Assert
        await ShouldBeForbiddenAsync(response, "MeetOperators.Forbidden");
    }

    [Fact]
    public async Task AddParticipant_ReturnsForbidden_ForMeetOperatorWhenRegistrationIsWithdrawn()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        (int nominationId, decimal limit) = await NominationTestApi.RegisterInClassAsync(_admin, meet, lifter);
        HttpResponseMessage removed = await NominationTestApi.RemoveAsync(_admin, meet, nominationId, "Meiddist");
        removed.EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await WeighInAsOperatorAsync(meet, lifter, limit - 1m);

        // Assert
        await ShouldBeForbiddenAsync(response, "MeetOperators.Forbidden");
    }

    [Fact]
    public async Task AddParticipant_ReturnsForbidden_ForMeetOperatorInInternationalMeet()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        (_, decimal limit) = await NominationTestApi.RegisterInClassAsync(_admin, meet, lifter);
        int meetId = await NominationTestApi.MeetIdAsync(_admin, meet);
        UpdateMeetCommand international = new UpdateMeetCommandBuilder()
            .WithStartDate(Today.AddDays(30))
            .WithIsInternational(true)
            .WithShowTeamPoints(false)
            .Build();
        HttpResponseMessage updated = await _admin.PutAsJsonAsync($"/meets/{meet}", international, CancellationToken.None);
        updated.EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await WeighInAsOperatorAsync(meetId, lifter, limit - 1m);

        // Assert
        await ShouldBeForbiddenAsync(response, "MeetOperators.Forbidden");
    }

    [Fact]
    public async Task AddParticipant_ReturnsMeetEnded_ForMeetOperatorAfterLastDay()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string meet = await NominationTestApi.CreateMeetAsync(_admin, startsInDays: -1, opensInDays: null);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);

        // Act
        HttpResponseMessage response = await WeighInAsOperatorAsync(meet, lifter, 80m);

        // Assert
        await ShouldBeForbiddenAsync(response, "MeetOperators.MeetEnded");
    }

    [Fact]
    public async Task AddParticipant_AddsUnregisteredLifter_ForAdmin()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);

        // Act
        HttpResponseMessage response = await NominationTestApi.WeighInAsync(_admin, meet, lifter, 80m);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task UpdateMeet_ReturnsForbidden_ForMeetOperator()
    {
        // Arrange
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        UpdateMeetCommand command = new UpdateMeetCommandBuilder().WithStartDate(Today.AddDays(30)).Build();

        // Act
        HttpResponseMessage response = await _operator.PutAsJsonAsync($"/meets/{meet}", command, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    private static async Task ShouldBeForbiddenAsync(HttpResponseMessage response, string code)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        using JsonDocument problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(CancellationToken.None));
        problem.RootElement.GetProperty("title").GetString().ShouldBe(code);
    }

    private async Task<HttpResponseMessage> WeighInAsOperatorAsync(string meetSlug, string athleteSlug, decimal bodyWeight) =>
        await WeighInAsOperatorAsync(await NominationTestApi.MeetIdAsync(_admin, meetSlug), athleteSlug, bodyWeight);

    private Task<HttpResponseMessage> WeighInAsOperatorAsync(int meetId, string athleteSlug, decimal bodyWeight) =>
        _operator.PostAsJsonAsync(
            $"/meets/{meetId}/participants",
            new AddParticipantCommand(athleteSlug, bodyWeight, null),
            CancellationToken.None);
}
