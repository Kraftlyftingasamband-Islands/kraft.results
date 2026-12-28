using System.Net;
using System.Net.Http.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.WebApi.Features.Attempts;
using KRAFT.Results.WebApi.Features.Records.ComputeRecords;
using KRAFT.Results.WebApi.IntegrationTests.Builders;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.IntegrationTests.Features.Clubs.ClubAdmins;
using KRAFT.Results.WebApi.IntegrationTests.Features.Nominations;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

using Record = KRAFT.Results.WebApi.Features.Records.Record;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Platforms;

// Record attempts on a running platform: a weight at least 0.5 kg above the current Icelandic record of a slot the lift
// counts for is exempt from the 2.5 kg steps, and its extra attempt follows at once. Each test first sets a squat record
// of 350.5 kg in the open class the running meet's lifters weigh in for, through a past meet with published results.
[Collection(nameof(NominationsCollection))]
public sealed class LivePlatformRecordAttemptTests(CollectionFixture fixture) : IAsyncLifetime
{
    private const decimal SquatRecord = 350.5m;

    private HttpClient _admin = null!;
    private RecordComputationChannel _channel = null!;

    public ValueTask InitializeAsync()
    {
        (_admin, _channel) = fixture.CreateAuthorizedHttpClientWithRecordComputation();
        return ValueTask.CompletedTask;
    }

    public ValueTask DisposeAsync()
    {
        _admin.Dispose();
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task RequestWeight_DoesNotWarn_ForARecordAttemptNotAMultipleOf2Point5AndUnder2Point5AboveAGoodLift()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetWithRecordAsync([[350m, 60m, 120m]]);
        (await MarkAsync(meet, await ReadAsync(meet), good: true)).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await RequestWeightAsync(meet, new RequestWeightCommand(lifters[0].ParticipationId, Discipline.Squat, 2, SquatRecord + 0.5m));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await ReadAsync(meet)).Current!.Weight.ShouldBe(351m);
    }

    [Fact]
    public async Task RequestWeight_Warns_WhenLessThan0Point5AboveTheRecord()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetWithRecordAsync([[350m, 60m, 120m]]);
        (await MarkAsync(meet, await ReadAsync(meet), good: true)).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await RequestWeightAsync(meet, new RequestWeightCommand(lifters[0].ParticipationId, Discipline.Squat, 2, SquatRecord));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        ErrorResponse error = (await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None))!;
        error.Code.ShouldBe(ErrorCodes.PlatformsWeightBreaksRule);
        error.Description.ShouldBe("350,5 er ekki margfeldi af 2,5 kg. 350,5 er minna en 2,5 kg yfir gildri tilraun, 350,0.");
    }

    [Fact]
    public async Task CorrectAttempt_DoesNotWarn_ForARecordAttemptNotAMultipleOf2Point5()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetWithRecordAsync([[350m, 60m, 120m]]);
        (await MarkAsync(meet, await ReadAsync(meet), good: true)).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await _admin.PostAsJsonAsync(
            Url(meet, "corrections/attempts"),
            new CorrectAttemptCommand(lifters[0].ParticipationId, Discipline.Squat, 1, SquatRecord + 1m, Good: true),
            CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task ExtraAttempt_FollowsAtOnce_ForARecordAttempt()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetWithRecordAsync([[352.5m, 60m, 120m], [355m, 60m, 120m], [357.5m, 60m, 120m]]);
        (await MarkAsync(meet, await ReadAsync(meet), good: false)).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await _admin.PostAsJsonAsync(Url(meet, "extra-attempts"), new LiftCommand(lifters[0].ParticipationId, Discipline.Squat, 1), CancellationToken.None);
        PlatformState state = await ReadAsync(meet);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        state.Position!.Round.ShouldBe((short)1);
        state.Current!.ParticipationId.ShouldBe(lifters[0].ParticipationId);
        state.Next.Select(n => n.ParticipationId).ShouldBe([lifters[1].ParticipationId, lifters[2].ParticipationId]);
    }

    [Fact]
    public async Task Undo_OfAMarkThatSetARecord_RemovesTheRecord()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetWithRecordAsync([[100m, 60m, 120m]]);
        int id = lifters[0].ParticipationId;
        await MarkUntilAsync(meet, Discipline.Deadlift, 3);
        (await RequestWeightAsync(meet, new RequestWeightCommand(id, Discipline.Deadlift, 3, 500m))).EnsureSuccessStatusCode();
        (await MarkAsync(meet, await ReadAsync(meet), good: true)).EnsureSuccessStatusCode();
        await _channel.WaitUntilDrainedAsync(TestContext.Current.CancellationToken);
        int attemptId = (await AttemptAsync(id, Discipline.Deadlift, 3)).AttemptId;
        (await RecordCountAsync(attemptId)).ShouldBeGreaterThan(0);

        // Act
        HttpResponseMessage response = await _admin.PostAsync(Url(meet, "undo"), null, CancellationToken.None);
        await _channel.WaitUntilDrainedAsync(TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await RecordCountAsync(attemptId)).ShouldBe(0);
    }

    [Fact]
    public async Task Display_MarksARecordAttempt_AtLeast0Point5AboveTheRecord()
    {
        // Arrange
        (string meet, _) = await RunningMeetWithRecordAsync([[SquatRecord + 0.5m, 60m, 120m]]);
        string key = (await _admin.GetFromJsonAsync<List<MeetDisplayLink>>($"/meets/{meet}/displays", CancellationToken.None))!.Single().Key;

        // Act
        DisplayState state = (await _admin.GetFromJsonAsync<DisplayState>($"/displays/{key}", CancellationToken.None))!;

        // Assert
        state.Current!.CurrentRecord.ShouldBe(SquatRecord);
    }

    [Fact]
    public async Task Display_DoesNotMarkARecordAttempt_LessThan0Point5AboveTheRecord()
    {
        // Arrange
        (string meet, _) = await RunningMeetWithRecordAsync([[SquatRecord, 60m, 120m]]);
        string key = (await _admin.GetFromJsonAsync<List<MeetDisplayLink>>($"/meets/{meet}/displays", CancellationToken.None))!.Single().Key;

        // Act
        DisplayState state = (await _admin.GetFromJsonAsync<DisplayState>($"/displays/{key}", CancellationToken.None))!;

        // Assert
        state.Current!.CurrentRecord.ShouldBeNull();
    }

    private static string Url(string meet, string action) => $"/meets/{meet}/platforms/1/{action}";

    private Task<HttpResponseMessage> MarkAsync(string meet, PlatformState state, bool good) =>
        _admin.PostAsJsonAsync(Url(meet, "marks"), new MarkLiftCommand(state.Current!.ParticipationId, state.Position!.Discipline, state.Position.Round, good), CancellationToken.None);

    private Task<HttpResponseMessage> RequestWeightAsync(string meet, RequestWeightCommand command) =>
        _admin.PostAsJsonAsync(Url(meet, "requested-weights"), command, CancellationToken.None);

    private async Task<PlatformState> ReadAsync(string meet)
    {
        HttpResponseMessage response = await _admin.GetAsync(Url(meet, string.Empty), CancellationToken.None);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<PlatformState>(CancellationToken.None))!;
    }

    private async Task MarkUntilAsync(string meet, Discipline discipline, short round)
    {
        for (int i = 0; i < 30; i++)
        {
            PlatformState state = await ReadAsync(meet);

            if (state.Position!.Discipline == discipline && state.Position.Round == round)
            {
                return;
            }

            (await MarkAsync(meet, state, good: true)).EnsureSuccessStatusCode();
        }

        throw new InvalidOperationException("The platform did not reach the round.");
    }

    private async Task<Attempt> AttemptAsync(int participationId, Discipline discipline, short round)
    {
        using IServiceScope scope = fixture.Factory!.Services.CreateScope();
        ResultsDbContext db = scope.ServiceProvider.GetRequiredService<ResultsDbContext>();
        return await db.Set<Attempt>().AsNoTracking().SingleAsync(a => a.ParticipationId == participationId && a.Discipline == discipline && a.Round == round, CancellationToken.None);
    }

    private async Task<int> RecordCountAsync(int attemptId)
    {
        using IServiceScope scope = fixture.Factory!.Services.CreateScope();
        ResultsDbContext db = scope.ServiceProvider.GetRequiredService<ResultsDbContext>();
        return await db.Set<Record>().CountAsync(r => r.AttemptId == attemptId, CancellationToken.None);
    }

    // A meet ongoing today with one platform and one group, each lifter weighed in with the given openers in lift order
    // and lot numbers in the lifters' order, after a past meet set the squat record of their class.
    private async Task<(string Meet, List<Lifter> Lifters)> RunningMeetWithRecordAsync(decimal[][] openers)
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

        await SetSquatRecordAsync(clubId, registered[0].Limit - 1m);
        await NominationTestApi.MoveMeetAsync(_admin, meet, startsInDays: 10);
        (await _admin.PostAsync($"/meets/{meet}/preparation/lots", null, CancellationToken.None)).EnsureSuccessStatusCode();
        (await _admin.PostAsync($"/meets/{meet}/preparation/groups/proposal", null, CancellationToken.None)).EnsureSuccessStatusCode();

        for (int i = 0; i < registered.Count; i++)
        {
            (await _admin.PutAsJsonAsync($"/meets/{meet}/preparation/lots/{registered[i].Slug}", new CorrectLotNumberCommand(100 + i), CancellationToken.None)).EnsureSuccessStatusCode();
        }

        await NominationTestApi.MoveMeetAsync(_admin, meet, startsInDays: 0);

        Discipline[] lifts = [Discipline.Squat, Discipline.Bench, Discipline.Deadlift];

        for (int i = 0; i < registered.Count; i++)
        {
            (string slug, decimal limit) = registered[i];
            List<Opener> lifterOpeners = [.. openers[i].Select((weight, lift) => new Opener(lifts[lift], weight))];
            (await _admin.PutAsJsonAsync($"/meets/{meet}/preparation/weigh-in/{slug}", new WeighInCommand(limit - 1m, lifterOpeners, RackSettings.None), CancellationToken.None)).EnsureSuccessStatusCode();
        }

        MeetWeighIn weighIn = (await _admin.GetFromJsonAsync<MeetWeighIn>($"/meets/{meet}/preparation/weigh-in", CancellationToken.None))!;
        Dictionary<string, int> participations = weighIn.Groups.SelectMany(g => g.Lifters).ToDictionary(l => l.AthleteSlug, l => l.ParticipationId!.Value);

        return (meet, [.. registered.Select(r => new Lifter(r.Slug, participations[r.Slug]))]);
    }

    // A lifter of the open class lifts a squat of 350.5 kg with a valid total in a meet with published results 20 days ago.
    private async Task SetSquatRecordAsync(int clubId, decimal bodyWeight)
    {
        string slug = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        CreateMeetCommand meetCommand = new CreateMeetCommandBuilder()
            .WithStartDate(NominationTestApi.Today.AddDays(-20))
            .WithPublishedResults(true)
            .Build();
        HttpResponseMessage meetResponse = await _admin.PostAsJsonAsync("/meets", meetCommand, CancellationToken.None);
        meetResponse.EnsureSuccessStatusCode();
        int meetId = await NominationTestApi.MeetIdAsync(_admin, meetResponse.Headers.Location!.ToString().TrimStart('/'));

        HttpResponseMessage participant = await _admin.PostAsJsonAsync($"/meets/{meetId}/participants", new AddParticipantCommand(slug, bodyWeight, "open"), CancellationToken.None);
        participant.EnsureSuccessStatusCode();
        int participationId = (await participant.Content.ReadFromJsonAsync<AddParticipantResponse>(CancellationToken.None))!.ParticipationId;

        foreach ((Discipline discipline, decimal weight) in new[] { (Discipline.Squat, SquatRecord), (Discipline.Bench, 50m), (Discipline.Deadlift, 50m) })
        {
            RecordAttemptCommand command = new RecordAttemptCommandBuilder().WithWeight(weight).WithGood(true).Build();
            (await _admin.PutAsJsonAsync($"/meets/{meetId}/participants/{participationId}/attempts/{(int)discipline}/1", command, CancellationToken.None)).EnsureSuccessStatusCode();
        }

        await _channel.WaitUntilDrainedAsync(TestContext.Current.CancellationToken);
    }

    private sealed record class Lifter(string Slug, int ParticipationId);
}
