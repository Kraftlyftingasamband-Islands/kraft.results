using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.ServerSentEvents;
using System.Text.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.Contracts.Users;
using KRAFT.Results.Tests.Shared;
using KRAFT.Results.WebApi.Features.Attempts;
using KRAFT.Results.WebApi.Features.Participations;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.IntegrationTests.Features.Clubs.ClubAdmins;
using KRAFT.Results.WebApi.IntegrationTests.Features.Nominations;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Platforms;

[Collection(nameof(NominationsCollection))]
public sealed class LivePlatformTests(CollectionFixture fixture) : IAsyncLifetime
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
    public async Task Order_RunsEachGroupsThreeRoundsOfALift_BeforeTheNextGroup_ThroughEveryLift()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m], [80m, 50m, 100m]], groups: 2);
        List<(int Group, Discipline Discipline, short Round, int Lifter)> seen = [];

        // Act
        for (int i = 0; i < 18; i++)
        {
            PlatformState state = await ReadAsync(meet);
            PlatformLifter current = state.Current.ShouldNotBeNull();
            seen.Add((state.Position!.GroupNumber, state.Position.Discipline, state.Position.Round, current.ParticipationId));
            (await MarkAsync(meet, state, good: true)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        PlatformState finished = await ReadAsync(meet);

        // Assert
        List<(int, Discipline, short, int)> expected = [];
        foreach (Discipline discipline in new[] { Discipline.Squat, Discipline.Bench, Discipline.Deadlift })
        {
            for (int group = 0; group < 2; group++)
            {
                for (short round = 1; round <= 3; round++)
                {
                    expected.Add((group + 1, discipline, round, lifters[group].ParticipationId));
                }
            }
        }

        seen.ShouldBe(expected);
        finished.Position.ShouldBeNull();
        finished.Current.ShouldBeNull();
    }

    [Fact]
    public async Task Order_PutsTheLowerLotNumberFirst_WhenWeightsTie()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m], [100m, 60m, 120m]], groups: 1);
        await CorrectLotAsync(meet, lifters[0], 2);
        await CorrectLotAsync(meet, lifters[1], 1);

        // Act
        PlatformState state = await ReadAsync(meet);

        // Assert
        state.Current!.ParticipationId.ShouldBe(lifters[1].ParticipationId);
        state.Next.ShouldHaveSingleItem().ParticipationId.ShouldBe(lifters[0].ParticipationId);
    }

    [Fact]
    public async Task Mark_RecordsTheWeightIpfGives_WhenNoWeightWasHandedIn()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[101m, 60m, 120m]], groups: 1);
        (await MarkAsync(meet, await ReadAsync(meet), good: true)).EnsureSuccessStatusCode();
        PlatformState second = await ReadAsync(meet);

        // Act
        HttpResponseMessage response = await MarkAsync(meet, second, good: false);

        // Assert
        second.Current!.Weight.ShouldBe(105m);
        second.Current.IsWeightGiven.ShouldBeTrue();
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        Attempt attempt = await AttemptAsync(lifters[0].ParticipationId, Discipline.Squat, 2);
        attempt.Weight.ShouldBe(105m);
        attempt.Good.ShouldBeFalse();
        attempt.JudgedAt.ShouldNotBeNull();
        PlatformState third = await ReadAsync(meet);
        third.Current!.Weight.ShouldBe(105m);
        third.Table.ShouldHaveSingleItem().Attempts[1].ShouldBe(new PlatformAttemptCell(2, 105m, false));
    }

    [Fact]
    public async Task Mark_UpdatesTheParticipationsBestLift_AsTypedResultsDo()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);

        // Act
        (await MarkAsync(meet, await ReadAsync(meet), good: true)).EnsureSuccessStatusCode();

        // Assert
        using IServiceScope scope = fixture.Factory!.Services.CreateScope();
        ResultsDbContext db = scope.ServiceProvider.GetRequiredService<ResultsDbContext>();
        decimal squat = await db.Set<Participation>()
            .Where(p => p.ParticipationId == lifters[0].ParticipationId)
            .Select(p => p.Squat)
            .SingleAsync(CancellationToken.None);
        squat.ShouldBe(100m);
    }

    [Fact]
    public async Task RequestWeight_ReordersTheRound_UnlessTheBarIsReadyForTheCurrentLifter()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m], [110m, 60m, 120m]], groups: 1);
        PlatformState before = await ReadAsync(meet);
        (await PostAsync(meet, "bar-ready", Slot(before))).EnsureSuccessStatusCode();

        // Act
        (await RequestWeightAsync(meet, new RequestWeightCommand(lifters[0].ParticipationId, Discipline.Squat, 1, 120m))).EnsureSuccessStatusCode();
        PlatformState locked = await ReadAsync(meet);

        // Assert
        before.Current!.ParticipationId.ShouldBe(lifters[0].ParticipationId);
        locked.Current!.ParticipationId.ShouldBe(lifters[0].ParticipationId);
        locked.Current.Weight.ShouldBe(120m);
        locked.Clock.ShouldNotBeNull().StoppedAt.ShouldBeNull();
    }

    [Fact]
    public async Task RequestWeight_ReordersTheRoundAtOnce_WithoutTheLock()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m], [110m, 60m, 120m]], groups: 1);

        // Act
        (await RequestWeightAsync(meet, new RequestWeightCommand(lifters[0].ParticipationId, Discipline.Squat, 1, 120m))).EnsureSuccessStatusCode();
        PlatformState state = await ReadAsync(meet);

        // Assert
        state.Current!.ParticipationId.ShouldBe(lifters[1].ParticipationId);
    }

    [Fact]
    public async Task LiftStarted_StopsTheLiftersMinute_AndMarkClearsIt()
    {
        // Arrange
        (string meet, _) = await RunningMeetAsync([[100m, 60m, 120m], [110m, 60m, 120m]], groups: 1);
        PlatformState state = await ReadAsync(meet);
        (await PostAsync(meet, "bar-ready", Slot(state))).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await PostAsync(meet, "lift-started", Slot(state));
        PlatformState started = await ReadAsync(meet);
        (await MarkAsync(meet, started, good: true)).EnsureSuccessStatusCode();
        PlatformState marked = await ReadAsync(meet);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        AttemptClock clock = started.Clock.ShouldNotBeNull();
        clock.StoppedAt.ShouldNotBeNull();
        marked.Clock.ShouldBeNull();
    }

    [Fact]
    public async Task LiftStarted_ReturnsConflict_BeforeTheBarIsReady()
    {
        // Arrange
        (string meet, _) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);

        // Act
        HttpResponseMessage response = await PostAsync(meet, "lift-started", Slot(await ReadAsync(meet)));

        // Assert
        await ShouldBeAsync(response, HttpStatusCode.Conflict, ErrorCodes.PlatformsBarNotReady);
    }

    [Fact]
    public async Task Mark_ReturnsConflict_AndSavesNothing_ForALifterWhoIsNotCurrent()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m], [110m, 60m, 120m]], groups: 1);

        // Act
        HttpResponseMessage response = await _operator.PostAsJsonAsync(
            Url(meet, "marks"),
            new MarkLiftCommand(lifters[1].ParticipationId, Discipline.Squat, 1, Good: true),
            CancellationToken.None);

        // Assert
        await ShouldBeAsync(response, HttpStatusCode.Conflict, ErrorCodes.PlatformsNotCurrent);
        (await AttemptCountAsync(lifters[1].ParticipationId)).ShouldBe(0);
    }

    [Fact]
    public async Task Mark_ReturnsConflict_WhenTheSameLiftIsMarkedTwice()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m], [110m, 60m, 120m]], groups: 1);
        PlatformState state = await ReadAsync(meet);
        (await MarkAsync(meet, state, good: true)).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await MarkAsync(meet, state, good: false);

        // Assert
        await ShouldBeAsync(response, HttpStatusCode.Conflict, ErrorCodes.PlatformsNotCurrent);
        (await AttemptCountAsync(lifters[0].ParticipationId)).ShouldBe(1);
    }

    [Fact]
    public async Task RequestWeight_ReturnsConflict_ForARoundAlreadyMarked()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);
        (await MarkAsync(meet, await ReadAsync(meet), good: true)).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await RequestWeightAsync(meet, new RequestWeightCommand(lifters[0].ParticipationId, Discipline.Squat, 1, 110m));

        // Assert
        await ShouldBeAsync(response, HttpStatusCode.Conflict, ErrorCodes.PlatformsRoundAlreadyMarked);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-2.5)]
    public async Task RequestWeight_ReturnsBadRequest_ForAWeightNotAboveZero(decimal weight)
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);

        // Act
        HttpResponseMessage response = await RequestWeightAsync(meet, new RequestWeightCommand(lifters[0].ParticipationId, Discipline.Squat, 2, weight));

        // Assert
        await ShouldBeAsync(response, HttpStatusCode.BadRequest, ErrorCodes.PlatformsWeightMustBePositive);
    }

    [Fact]
    public async Task Order_LeavesOutALifterWithoutAnOpener_UntilOneIsTyped()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m], []], groups: 1);
        (await MarkAsync(meet, await ReadAsync(meet), good: true)).EnsureSuccessStatusCode();
        PlatformState waiting = await ReadAsync(meet);

        // Act
        (await RequestWeightAsync(meet, new RequestWeightCommand(lifters[1].ParticipationId, Discipline.Squat, 1, 90m))).EnsureSuccessStatusCode();
        PlatformState joined = await ReadAsync(meet);

        // Assert
        waiting.Position!.Round.ShouldBe((short)1);
        waiting.Current.ShouldBeNull();
        waiting.MissingOpeners.ShouldHaveSingleItem().ParticipationId.ShouldBe(lifters[1].ParticipationId);
        joined.Current!.ParticipationId.ShouldBe(lifters[1].ParticipationId);
        joined.MissingOpeners.ShouldBeEmpty();
    }

    [Fact]
    public async Task Stream_SendsTheState_OnConnecting_AndAfterAMark()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m], [110m, 60m, 120m]], groups: 1);
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(30));
        using HttpRequestMessage request = new(HttpMethod.Get, Url(meet, "stream"));
        using HttpResponseMessage response = await _operator.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
        response.EnsureSuccessStatusCode();
        await using Stream body = await response.Content.ReadAsStreamAsync(timeout.Token);
        await using IAsyncEnumerator<SseItem<string>> events = SseParser.Create(body).EnumerateAsync(timeout.Token).GetAsyncEnumerator(timeout.Token);
        PlatformState first = await NextStateAsync(events);

        // Act
        (await MarkAsync(meet, first, good: true)).EnsureSuccessStatusCode();
        PlatformState afterMark = await NextStateAsync(events);

        // Assert
        first.Current!.ParticipationId.ShouldBe(lifters[0].ParticipationId);
        afterMark.Current!.ParticipationId.ShouldBe(lifters[1].ParticipationId);
        afterMark.PendingWeights.ShouldHaveSingleItem().ParticipationId.ShouldBe(lifters[0].ParticipationId);
    }

    [Fact]
    public async Task Get_ReturnsConflict_OnADayTheMeetIsNotOngoing()
    {
        // Arrange
        (string meet, _) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);
        await NominationTestApi.MoveMeetAsync(_admin, meet, startsInDays: 3);

        // Act
        HttpResponseMessage response = await _operator.GetAsync(Url(meet, string.Empty), CancellationToken.None);

        // Assert
        await ShouldBeAsync(response, HttpStatusCode.Conflict, ErrorCodes.PlatformsMeetNotOngoing);
    }

    [Fact]
    public async Task Get_ReturnsUnauthorized_ForAnAnonymousCaller()
    {
        // Arrange
        (string meet, _) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);

        // Act
        HttpResponseMessage response = await _anonymous.GetAsync(Url(meet, "stream"), CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    private static string Url(string meet, string action) => $"/meets/{meet}/platforms/1/{action}";

    private static LiftCommand Slot(PlatformState state) =>
        new(state.Current!.ParticipationId, state.Position!.Discipline, state.Position.Round);

    private static async Task<PlatformState> NextStateAsync(IAsyncEnumerator<SseItem<string>> events)
    {
        while (await events.MoveNextAsync())
        {
            if (events.Current.EventType == "state")
            {
                return JsonSerializer.Deserialize<PlatformState>(events.Current.Data, JsonSerializerOptions.Web)!;
            }
        }

        throw new InvalidOperationException("The stream ended.");
    }

    private static async Task ShouldBeAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        response.StatusCode.ShouldBe(status);
        (await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None))!.Code.ShouldBe(code);
    }

    private Task<HttpResponseMessage> PostAsync(string meet, string action, LiftCommand command) =>
        _operator.PostAsJsonAsync(Url(meet, action), command, CancellationToken.None);

    private Task<HttpResponseMessage> MarkAsync(string meet, PlatformState state, bool good) =>
        _operator.PostAsJsonAsync(Url(meet, "marks"), new MarkLiftCommand(state.Current!.ParticipationId, state.Position!.Discipline, state.Position.Round, good), CancellationToken.None);

    private Task<HttpResponseMessage> RequestWeightAsync(string meet, RequestWeightCommand command) =>
        _operator.PostAsJsonAsync(Url(meet, "requested-weights"), command, CancellationToken.None);

    private async Task<PlatformState> ReadAsync(string meet)
    {
        HttpResponseMessage response = await _operator.GetAsync(Url(meet, string.Empty), CancellationToken.None);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<PlatformState>(CancellationToken.None))!;
    }

    private async Task CorrectLotAsync(string meet, Lifter lifter, int lot) =>
        (await _operator.PutAsJsonAsync($"/meets/{meet}/preparation/lots/{lifter.Slug}", new CorrectLotNumberCommand(lot), CancellationToken.None)).EnsureSuccessStatusCode();

    private async Task<Attempt> AttemptAsync(int participationId, Discipline discipline, short round)
    {
        using IServiceScope scope = fixture.Factory!.Services.CreateScope();
        ResultsDbContext db = scope.ServiceProvider.GetRequiredService<ResultsDbContext>();
        return await db.Set<Attempt>().AsNoTracking().SingleAsync(a => a.ParticipationId == participationId && a.Discipline == discipline && a.Round == round, CancellationToken.None);
    }

    private async Task<int> AttemptCountAsync(int participationId)
    {
        using IServiceScope scope = fixture.Factory!.Services.CreateScope();
        ResultsDbContext db = scope.ServiceProvider.GetRequiredService<ResultsDbContext>();
        return await db.Set<Attempt>().CountAsync(a => a.ParticipationId == participationId, CancellationToken.None);
    }

    // A meet ongoing today with one platform. Each lifter is weighed in with the given openers, in lift order; with two
    // groups the second lifter lifts in group 2, and lot numbers follow the lifters' order.
    private async Task<(string Meet, List<Lifter> Lifters)> RunningMeetAsync(decimal[][] openers, int groups)
    {
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        List<(string Slug, decimal Limit)> registered = [];

        for (int i = 0; i < openers.Length; i++)
        {
            string slug = await NominationTestApi.CreateLifterAsync(_admin, clubId);
            (_, decimal limit) = await NominationTestApi.RegisterInClassAsync(_admin, meet, slug);
            registered.Add((slug, limit));
        }

        await NominationTestApi.MoveMeetAsync(_admin, meet, startsInDays: 10);
        (await _operator.PostAsync($"/meets/{meet}/preparation/lots", null, CancellationToken.None)).EnsureSuccessStatusCode();
        (await _operator.PostAsync($"/meets/{meet}/preparation/groups/proposal", null, CancellationToken.None)).EnsureSuccessStatusCode();

        for (int i = 0; i < registered.Count; i++)
        {
            (await _operator.PutAsJsonAsync($"/meets/{meet}/preparation/lots/{registered[i].Slug}", new CorrectLotNumberCommand(100 + i), CancellationToken.None)).EnsureSuccessStatusCode();
        }

        if (groups == 2)
        {
            MeetPreparation preparation = (await _operator.GetFromJsonAsync<MeetPreparation>($"/meets/{meet}/preparation/", CancellationToken.None))!;
            HttpResponseMessage added = await _operator.PostAsJsonAsync($"/meets/{meet}/preparation/groups", new AddGroupCommand(preparation.Platforms[0].PlatformId), CancellationToken.None);
            added.EnsureSuccessStatusCode();
            int groupId = await added.Content.ReadFromJsonAsync<int>(CancellationToken.None);
            (await _operator.PutAsJsonAsync($"/meets/{meet}/preparation/lifters/group", new MoveLiftersCommand([registered[1].Slug], groupId), CancellationToken.None)).EnsureSuccessStatusCode();
        }

        await NominationTestApi.MoveMeetAsync(_admin, meet, startsInDays: 0);

        Discipline[] lifts = [Discipline.Squat, Discipline.Bench, Discipline.Deadlift];
        List<Lifter> lifters = [];

        for (int i = 0; i < registered.Count; i++)
        {
            (string slug, decimal limit) = registered[i];
            List<Opener> lifterOpeners = [.. openers[i].Select((weight, lift) => new Opener(lifts[lift], weight))];
            (await _operator.PutAsJsonAsync($"/meets/{meet}/preparation/weigh-in/{slug}", new WeighInCommand(limit - 1m, lifterOpeners, RackSettings.None), CancellationToken.None)).EnsureSuccessStatusCode();
        }

        MeetWeighIn weighIn = (await _operator.GetFromJsonAsync<MeetWeighIn>($"/meets/{meet}/preparation/weigh-in", CancellationToken.None))!;
        Dictionary<string, int> participations = weighIn.Groups.SelectMany(g => g.Lifters).ToDictionary(l => l.AthleteSlug, l => l.ParticipationId!.Value);

        foreach ((string slug, _) in registered)
        {
            lifters.Add(new Lifter(slug, participations[slug]));
        }

        return (meet, lifters);
    }

    private sealed record class Lifter(string Slug, int ParticipationId);
}
