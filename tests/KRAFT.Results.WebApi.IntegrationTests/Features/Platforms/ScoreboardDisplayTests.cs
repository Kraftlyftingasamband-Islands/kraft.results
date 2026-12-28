using System.Net.Http.Headers;
using System.Net.Http.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.Contracts.Users;
using KRAFT.Results.Tests.Shared;
using KRAFT.Results.WebApi.IntegrationTests.Builders;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.IntegrationTests.Features.Nominations;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Platforms;

// The display state carries what the scoreboard shows: the current group's rows by place, and for the current lifter
// the club, class, lift and round, and the place a good lift would give.
[Collection(nameof(NominationsCollection))]
public sealed class ScoreboardDisplayTests(CollectionFixture fixture) : IAsyncLifetime
{
    private readonly HttpClient _admin = fixture.CreateAuthorizedHttpClient();
    private readonly HttpClient _operator = fixture.Factory!.CreateClient();
    private readonly HttpClient _anonymous = fixture.Factory!.CreateClient();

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
        _anonymous.Dispose();
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task Get_ReturnsTheGroupsRows_WithJudgedAndHandedInWeights()
    {
        // Arrange
        (string meet, List<LiveLifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m], [110m, 65m, 130m]]);
        string key = await KeyAsync(meet);
        await MarkCurrentAsync(meet, good: false);

        // Act
        DisplayState state = await ReadAsync(key);

        // Assert
        state.Disciplines.ShouldBe([Discipline.Squat, Discipline.Bench, Discipline.Deadlift]);
        state.CalcPlaces.ShouldBeTrue();
        state.Rows.Select(r => r.ParticipationId).ShouldBe([lifters[0].ParticipationId, lifters[1].ParticipationId]);
        DisplayRow first = state.Rows[0];
        first.Lot.ShouldBe(100);
        first.ClubShort.ShouldNotBeNullOrWhiteSpace();
        first.WeightClass.ShouldNotBeNullOrWhiteSpace();
        first.AgeClass.ShouldBe("open");
        first.Total.ShouldBe(0m);
        first.Place.ShouldBe(0);
        first.Attempts.Select(a => (a.Discipline, a.Round, a.Weight, a.Good)).ShouldBe(
        [
            (Discipline.Squat, (short)1, 100m, false),
            (Discipline.Squat, (short)2, null, null),
            (Discipline.Squat, (short)3, null, null),
            (Discipline.Bench, (short)1, 60m, null),
            (Discipline.Bench, (short)2, null, null),
            (Discipline.Bench, (short)3, null, null),
            (Discipline.Deadlift, (short)1, 120m, null),
            (Discipline.Deadlift, (short)2, null, null),
            (Discipline.Deadlift, (short)3, null, null),
        ]);
    }

    [Fact]
    public async Task Get_DescribesTheCurrentLifterAndNamesTheNextById()
    {
        // Arrange
        (string meet, List<LiveLifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m], [110m, 65m, 130m]]);
        string key = await KeyAsync(meet);

        // Act
        DisplayState state = await ReadAsync(key);

        // Assert
        DisplayLifter current = state.Current.ShouldNotBeNull();
        current.ParticipationId.ShouldBe(lifters[0].ParticipationId);
        current.ClubShort.ShouldNotBeNullOrWhiteSpace();
        current.WeightClass.ShouldNotBeNullOrWhiteSpace();
        current.Discipline.ShouldBe(Discipline.Squat);
        current.Round.ShouldBe((short)1);
        current.CurrentRecord.ShouldBeNull();
        current.PlaceIfGood.ShouldBeNull();
        state.Next.ShouldNotBeNull().ParticipationId.ShouldBe(lifters[1].ParticipationId);
    }

    [Fact]
    public async Task Get_InTheLastLift_GivesThePlaceAGoodLiftWouldGive_AndOrdersRowsByStoredPlace()
    {
        // Arrange
        (string meet, List<LiveLifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m], [110m, 65m, 130m]]);
        string key = await KeyAsync(meet);
        await MarkUntilAsync(meet, Discipline.Deadlift, 1);
        await MarkCurrentAsync(meet, good: true);

        // Act
        DisplayState state = await ReadAsync(key);

        // Assert
        DisplayLifter current = state.Current.ShouldNotBeNull();
        current.ParticipationId.ShouldBe(lifters[1].ParticipationId);
        current.PlaceIfGood.ShouldBe(1);
        state.Rows.Select(r => (r.ParticipationId, r.Total, r.Place)).ShouldBe(
        [
            (lifters[0].ParticipationId, 290m, 1),
            (lifters[1].ParticipationId, 0m, 0),
        ]);
    }

    [Fact]
    public async Task Get_AfterTheLastLiftOfBoth_OrdersRowsByPlace()
    {
        // Arrange
        (string meet, List<LiveLifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m], [110m, 65m, 130m]]);
        string key = await KeyAsync(meet);
        await MarkUntilAsync(meet, Discipline.Deadlift, 2);

        // Act
        DisplayState state = await ReadAsync(key);

        // Assert
        state.Rows.Select(r => (r.ParticipationId, r.Total, r.Place)).ShouldBe(
        [
            (lifters[1].ParticipationId, 315m, 1),
            (lifters[0].ParticipationId, 290m, 2),
        ]);
    }

    [Fact]
    public async Task Get_GivesNoPlace_WhenTheMeetDoesNotCalculatePlaces()
    {
        // Arrange
        (string meet, _) = await RunningMeetAsync([[100m, 60m, 120m], [110m, 65m, 130m]]);
        string key = await KeyAsync(meet);
        await TurnOffPlacesAsync(meet);
        await MarkUntilAsync(meet, Discipline.Deadlift, 1);

        // Act
        DisplayState state = await ReadAsync(key);

        // Assert
        state.CalcPlaces.ShouldBeFalse();
        state.Current.ShouldNotBeNull().PlaceIfGood.ShouldBeNull();
    }

    [Fact]
    public async Task Get_HasNoRows_BeforeThePlatformsFirstLift()
    {
        // Arrange
        (string meet, _) = await RunningMeetAsync([[100m, 60m, 120m]]);
        string key = await KeyAsync(meet);

        // Act
        DisplayState state = await ReadAsync(key);

        // Assert
        state.Current.ShouldNotBeNull();
        state.Rows.ShouldBeEmpty();
    }

    [Fact]
    public async Task Get_HasNoRows_OnceThePlatformIsFinished()
    {
        // Arrange
        (string meet, _) = await RunningMeetAsync([[100m, 60m, 120m]]);
        string key = await KeyAsync(meet);
        await MarkUntilAsync(meet, Discipline.Deadlift, 3);
        await MarkCurrentAsync(meet, good: true);

        // Act
        DisplayState state = await ReadAsync(key);

        // Assert
        state.Current.ShouldBeNull();
        state.Rows.ShouldBeEmpty();
    }

    private async Task TurnOffPlacesAsync(string meet)
    {
        UpdateMeetCommand command = new UpdateMeetCommandBuilder()
            .WithTitle($"Moved {Guid.NewGuid():N}")
            .WithStartDate(NominationTestApi.Today)
            .WithRegistrationOpensOn(NominationTestApi.Today.AddDays(-30))
            .WithCalcPlaces(false)
            .WithShowTeamPoints(false)
            .Build();
        (await _admin.PutAsJsonAsync($"/meets/{meet}", command, CancellationToken.None)).EnsureSuccessStatusCode();
    }

    private async Task<string> KeyAsync(string meet)
    {
        List<MeetDisplayLink> links = (await _operator.GetFromJsonAsync<List<MeetDisplayLink>>($"/meets/{meet}/displays", CancellationToken.None))!;
        return links.ShouldHaveSingleItem().Key;
    }

    private async Task<DisplayState> ReadAsync(string key)
    {
        HttpResponseMessage response = await _anonymous.GetAsync($"/displays/{key}", CancellationToken.None);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<DisplayState>(CancellationToken.None))!;
    }

    private async Task<PlatformState> PlatformAsync(string meet) =>
        (await _operator.GetFromJsonAsync<PlatformState>($"/meets/{meet}/platforms/1/", CancellationToken.None))!;

    private async Task MarkCurrentAsync(string meet, bool good)
    {
        PlatformState state = await PlatformAsync(meet);
        MarkLiftCommand command = new(state.Current!.ParticipationId, state.Position!.Discipline, state.Position.Round, good);
        (await _operator.PostAsJsonAsync($"/meets/{meet}/platforms/1/marks", command, CancellationToken.None)).EnsureSuccessStatusCode();
    }

    // Marks every lift good until the platform reaches the round; with no weight handed in, each later round is 2.5 kg up.
    private async Task MarkUntilAsync(string meet, Discipline discipline, short round)
    {
        for (int i = 0; i < 40; i++)
        {
            PlatformState state = await PlatformAsync(meet);

            if (state.Position!.Discipline == discipline && state.Position.Round == round)
            {
                return;
            }

            await MarkCurrentAsync(meet, good: true);
        }

        throw new InvalidOperationException("The platform did not reach the round.");
    }

    private Task<(string Meet, List<LiveLifter> Lifters)> RunningMeetAsync(decimal[][] openers) =>
        LivePlatformTestApi.RunningMeetAsync(_admin, _operator, openers, groups: 1);
}
