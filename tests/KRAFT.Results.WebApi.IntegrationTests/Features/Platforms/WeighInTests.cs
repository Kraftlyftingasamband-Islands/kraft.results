using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.Contracts.Users;
using KRAFT.Results.Tests.Shared;
using KRAFT.Results.WebApi.Features.Attempts;
using KRAFT.Results.WebApi.Features.Nominations;
using KRAFT.Results.WebApi.Features.Participations;
using KRAFT.Results.WebApi.Features.Platforms;
using KRAFT.Results.WebApi.Features.Platforms.Live;
using KRAFT.Results.WebApi.Features.Records.ComputeRecords;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.IntegrationTests.Builders;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.IntegrationTests.Features.Clubs.ClubAdmins;
using KRAFT.Results.WebApi.IntegrationTests.Features.Nominations;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

using Record = KRAFT.Results.WebApi.Features.Records.Record;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Platforms;

// A collection of its own: a record another test class sets would move the weight an opener is warned above.
[Collection(nameof(WeighInCollection))]
public sealed class WeighInTests(CollectionFixture fixture) : IAsyncLifetime
{
    private const int BenchpressMeetTypeId = 2;
    private const int DeadliftMeetTypeId = 3;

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

        // The heaviest equipped records of the current era: men 230, 130 and 250 kg, women 120 kg in the squat.
        // The only classic one is the men's squat of 195 kg.
        await ExecuteSqlAsync(BaseSeedSql.SeedBaseAttempts());
        await ExecuteSqlAsync(BaseSeedSql.SeedBaseRecords());
    }

    public async ValueTask DisposeAsync()
    {
        await ExecuteSqlAsync("DELETE FROM Records WHERE CreatedBy = 'seed'; DELETE FROM Attempts WHERE CreatedBy = 'seed';");
        _admin.Dispose();
        _operator.Dispose();
        _anonymous.Dispose();
    }

    [Fact]
    public async Task WeighIn_SavesBodyWeightAndOpeners_ForARegisteredLifter()
    {
        // Arrange
        (string meet, List<(string Slug, decimal Limit)> lifters) = await ClosedMeetWithLiftersAsync(1);
        (string slug, decimal limit) = lifters[0];
        WeighInCommand command = new(limit - 1m, [new(Discipline.Squat, 100m), new(Discipline.Bench, 57.5m), new(Discipline.Deadlift, 120m)]);

        // Act
        HttpResponseMessage response = await WeighInAsync(_operator, meet, slug, command);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        WeighInLifter lifter = (await ReadAsync(_operator, meet)).Unplaced.ShouldHaveSingleItem();
        lifter.ParticipationId.ShouldNotBeNull();
        lifter.BodyWeight.ShouldBe(limit - 1m);
        lifter.Openers.ShouldBe([new(Discipline.Squat, 100m), new(Discipline.Bench, 57.5m), new(Discipline.Deadlift, 120m)]);
    }

    [Fact]
    public async Task WeighIn_SavesBodyWeightAlone_WhenNoOpenersAreGiven()
    {
        // Arrange
        (string meet, List<(string Slug, decimal Limit)> lifters) = await ClosedMeetWithLiftersAsync(1);

        // Act
        HttpResponseMessage response = await WeighInAsync(_operator, meet, lifters[0].Slug, new WeighInCommand(lifters[0].Limit - 1m, []));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        WeighInLifter lifter = (await ReadAsync(_operator, meet)).Unplaced.ShouldHaveSingleItem();
        lifter.BodyWeight.ShouldBe(lifters[0].Limit - 1m);
        lifter.Openers.ShouldBeEmpty();
    }

    [Fact]
    public async Task WeighIn_RefusesABodyWeightOutsideTheRegisteredClass_AndSavesNothing()
    {
        // Arrange
        (string meet, List<(string Slug, decimal Limit)> lifters) = await ClosedMeetWithLiftersAsync(1);
        WeighInCommand command = new(lifters[0].Limit + 5m, [new(Discipline.Squat, 100m)]);

        // Act
        HttpResponseMessage response = await WeighInAsync(_operator, meet, lifters[0].Slug, command);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None))!.Code.ShouldBe(ErrorCodes.MeetsOutsideRegisteredWeightClass);
        WeighInLifter lifter = (await ReadAsync(_operator, meet)).Unplaced.ShouldHaveSingleItem();
        lifter.ParticipationId.ShouldBeNull();
        lifter.Openers.ShouldBeEmpty();
        lifter.RegisteredClass.ShouldBe(lifters[0].Limit.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task WeighIn_ReplacesBodyWeightAndOpeners_OfAWeighedLifter()
    {
        // Arrange
        (string meet, List<(string Slug, decimal Limit)> lifters) = await ClosedMeetWithLiftersAsync(1);
        (string slug, decimal limit) = lifters[0];
        (await WeighInAsync(_operator, meet, slug, new WeighInCommand(limit - 1m, [new(Discipline.Squat, 100m), new(Discipline.Bench, 60m)]))).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await WeighInAsync(_operator, meet, slug, new WeighInCommand(limit - 2m, [new(Discipline.Squat, 102.5m)]));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        WeighInLifter lifter = (await ReadAsync(_operator, meet)).Unplaced.ShouldHaveSingleItem();
        lifter.BodyWeight.ShouldBe(limit - 2m);
        lifter.Openers.ShouldBe([new(Discipline.Squat, 102.5m)]);
    }

    [Fact]
    public async Task WeighIn_RefusesAChangedBodyWeightOutsideTheRegisteredClass_AndKeepsTheSavedWeighIn()
    {
        // Arrange
        (string meet, List<(string Slug, decimal Limit)> lifters) = await ClosedMeetWithLiftersAsync(1);
        (string slug, decimal limit) = lifters[0];
        (await WeighInAsync(_operator, meet, slug, new WeighInCommand(limit - 1m, [new(Discipline.Squat, 100m)]))).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await WeighInAsync(_operator, meet, slug, new WeighInCommand(limit + 5m, [new(Discipline.Squat, 110m)]));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        WeighInLifter lifter = (await ReadAsync(_operator, meet)).Unplaced.ShouldHaveSingleItem();
        lifter.BodyWeight.ShouldBe(limit - 1m);
        lifter.Openers.ShouldBe([new(Discipline.Squat, 100m)]);
    }

    [Fact]
    public async Task WeighIn_AddsOpeners_ToALifterWeighedInOnTheResultsPage()
    {
        // Arrange
        (string meet, List<(string Slug, decimal Limit)> lifters) = await ClosedMeetWithLiftersAsync(1);
        (string slug, decimal limit) = lifters[0];
        (await NominationTestApi.WeighInAsync(_admin, meet, slug, limit - 1m)).EnsureSuccessStatusCode();
        WeighInLifter before = (await ReadAsync(_operator, meet)).Unplaced.ShouldHaveSingleItem();

        // Act
        HttpResponseMessage response = await WeighInAsync(_operator, meet, slug, new WeighInCommand(limit - 1m, [new(Discipline.Deadlift, 150m)]));

        // Assert
        before.ParticipationId.ShouldNotBeNull();
        before.Openers.ShouldBeEmpty();
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        WeighInLifter after = (await ReadAsync(_operator, meet)).Unplaced.ShouldHaveSingleItem();
        after.ParticipationId.ShouldBe(before.ParticipationId);
        after.Openers.ShouldBe([new(Discipline.Deadlift, 150m)]);
    }

    [Fact]
    public async Task WeighIn_TakesTheLifterOffTheAwaitingWeighInList()
    {
        // Arrange
        (string meet, List<(string Slug, decimal Limit)> lifters) = await ClosedMeetWithLiftersAsync(2);

        // Act
        (await WeighInAsync(_operator, meet, lifters[0].Slug, new WeighInCommand(lifters[0].Limit - 1m, []))).EnsureSuccessStatusCode();

        // Assert
        List<AwaitingWeighInLifter> awaiting = await NominationTestApi.ReadAwaitingWeighInAsync(_admin, meet);
        awaiting.ShouldHaveSingleItem().AthleteSlug.ShouldBe(lifters[1].Slug);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-2.5)]
    public async Task WeighIn_ReturnsBadRequest_ForAnOpenerThatIsNotAboveZero(decimal weight)
    {
        // Arrange
        (string meet, List<(string Slug, decimal Limit)> lifters) = await ClosedMeetWithLiftersAsync(1);
        WeighInCommand command = new(lifters[0].Limit - 1m, [new(Discipline.Bench, weight)]);

        // Act
        HttpResponseMessage response = await WeighInAsync(_operator, meet, lifters[0].Slug, command);

        // Assert
        await ShouldBeBadRequestAsync(response, ErrorCodes.WeighInOpenerMustBePositive);
    }

    [Fact]
    public async Task WeighIn_ReturnsBadRequest_ForTwoOpenersOfOneLift()
    {
        // Arrange
        (string meet, List<(string Slug, decimal Limit)> lifters) = await ClosedMeetWithLiftersAsync(1);
        WeighInCommand command = new(lifters[0].Limit - 1m, [new(Discipline.Bench, 60m), new(Discipline.Bench, 62.5m)]);

        // Act
        HttpResponseMessage response = await WeighInAsync(_operator, meet, lifters[0].Slug, command);

        // Assert
        await ShouldBeBadRequestAsync(response, ErrorCodes.WeighInDuplicateOpener);
    }

    [Fact]
    public async Task WeighIn_ReturnsBadRequest_ForAnOpenerOfALiftTheMeetDoesNotContest()
    {
        // Arrange
        (string meet, string lifter) = await BenchMeetWithLifterAsync();

        // Act
        HttpResponseMessage response = await WeighInAsync(_admin, meet, lifter, new WeighInCommand(80m, [new(Discipline.Squat, 100m)]));

        // Assert
        await ShouldBeBadRequestAsync(response, ErrorCodes.WeighInLiftNotContested);
    }

    [Fact]
    public async Task GetWeighIn_ListsOnlyTheLiftsTheMeetContests()
    {
        // Arrange
        (string meet, string lifter) = await BenchMeetWithLifterAsync();
        (await WeighInAsync(_admin, meet, lifter, new WeighInCommand(80m, [new(Discipline.Bench, 100m)]))).EnsureSuccessStatusCode();

        // Act
        MeetWeighIn weighIn = await ReadAsync(_admin, meet);

        // Assert
        weighIn.Disciplines.ShouldBe([Discipline.Bench]);
        WeighInLifter weighed = weighIn.Unplaced.ShouldHaveSingleItem();
        weighed.Openers.ShouldBe([new(Discipline.Bench, 100m)]);
    }

    [Fact]
    public async Task GetWeighIn_AnswersTheMeetsTitle()
    {
        // Arrange
        string title = $"Vigtunarmót {Guid.NewGuid():N}";
        CreateMeetCommand command = new CreateMeetCommandBuilder()
            .WithTitle(title)
            .WithStartDate(NominationTestApi.Today.AddDays(10))
            .Build();
        HttpResponseMessage created = await _admin.PostAsJsonAsync("/meets", command, CancellationToken.None);
        created.EnsureSuccessStatusCode();
        string meet = created.Headers.Location!.ToString().TrimStart('/');

        // Act
        MeetWeighIn weighIn = await ReadAsync(_operator, meet);

        // Assert
        weighIn.MeetTitle.ShouldBe(title);
    }

    [Fact]
    public async Task WeighIn_RecordsNoAttempt_AndLeavesResultsUnchanged()
    {
        // Arrange
        (string meet, List<(string Slug, decimal Limit)> lifters) = await ClosedMeetWithLiftersAsync(1);
        (string slug, decimal limit) = lifters[0];
        WeighInCommand command = new(limit - 1m, [new(Discipline.Squat, 100m), new(Discipline.Bench, 60m), new(Discipline.Deadlift, 120m)]);

        // Act
        (await WeighInAsync(_operator, meet, slug, command)).EnsureSuccessStatusCode();

        // Assert
        int participationId = (await ReadAsync(_operator, meet)).Unplaced.ShouldHaveSingleItem().ParticipationId!.Value;
        await using AsyncServiceScope scope = fixture.Factory!.Services.CreateAsyncScope();
        ResultsDbContext dbContext = scope.ServiceProvider.GetRequiredService<ResultsDbContext>();
        Participation participation = await dbContext.Set<Participation>().AsNoTracking().SingleAsync(p => p.ParticipationId == participationId, CancellationToken.None);
        (await dbContext.Set<RequestedWeight>().CountAsync(r => r.ParticipationId == participationId, CancellationToken.None)).ShouldBe(3);
        (await dbContext.Set<Attempt>().AnyAsync(a => a.ParticipationId == participationId, CancellationToken.None)).ShouldBeFalse();
        (await dbContext.Set<Record>().AnyAsync(r => r.Attempt!.ParticipationId == participationId, CancellationToken.None)).ShouldBeFalse();
        participation.Squat.ShouldBe(0m);
        participation.Benchpress.ShouldBe(0m);
        participation.Deadlift.ShouldBe(0m);
        participation.Total.ShouldBe(0m);
        participation.Disqualified.ShouldBeFalse();
        participation.Place.ShouldBe(-1);
        MeetDetails? details = await _admin.GetFromJsonAsync<MeetDetails>($"/meets/{meet}", CancellationToken.None);

        // The registered lifters still show in place of results: a meet shows them only while it has no attempt.
        details!.ShowsRegistrations.ShouldBeTrue();
    }

    [Fact]
    public async Task RemoveParticipant_RemovesItsRequestedWeights()
    {
        // Arrange
        (string meet, List<(string Slug, decimal Limit)> lifters) = await ClosedMeetWithLiftersAsync(1);
        (await WeighInAsync(_operator, meet, lifters[0].Slug, new WeighInCommand(lifters[0].Limit - 1m, [new(Discipline.Squat, 100m)]))).EnsureSuccessStatusCode();
        int participationId = (await ReadAsync(_operator, meet)).Unplaced.ShouldHaveSingleItem().ParticipationId!.Value;
        int meetId = await NominationTestApi.MeetIdAsync(_admin, meet);

        // Act
        HttpResponseMessage response = await _admin.DeleteAsync($"/meets/{meetId}/participants/{participationId}", CancellationToken.None);

        // Assert
        response.EnsureSuccessStatusCode();
        await using AsyncServiceScope scope = fixture.Factory!.Services.CreateAsyncScope();
        ResultsDbContext dbContext = scope.ServiceProvider.GetRequiredService<ResultsDbContext>();
        (await dbContext.Set<RequestedWeight>().AnyAsync(r => r.ParticipationId == participationId, CancellationToken.None)).ShouldBeFalse();
    }

    [Fact]
    public async Task AddParticipant_ReturnsConflictAndSavesNothing_WhenTheRegistrationIsWithdrawnWhileTheLifterIsBeingAdded()
    {
        // Arrange
        (string meet, List<(string Slug, decimal Limit)> lifters) = await ClosedMeetWithLiftersAsync(1);
        (string slug, decimal limit) = lifters[0];

        // Act
        HttpResponseMessage response = await RegistrationRace.SendWhileRegistrationChangesAsync(
            fixture,
            _admin,
            meet,
            () => NominationTestApi.WeighInAsync(_admin, meet, slug, limit - 1m),
            (registration, user) => registration.Withdraw(user, DateTime.UtcNow));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None))!.Code.ShouldBe("Meets.AthleteAlreadyRegistered");
        (await ReadAsync(_operator, meet)).Unplaced.ShouldBeEmpty();
    }

    [Fact]
    public async Task AnonymousReads_ReturnNoRequestedWeight()
    {
        // Arrange
        (string meet, List<(string Slug, decimal Limit)> lifters) = await ClosedMeetWithLiftersAsync(1);
        (await WeighInAsync(_operator, meet, lifters[0].Slug, new WeighInCommand(lifters[0].Limit - 1m, [new(Discipline.Squat, 187.5m)]))).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage weighIn = await _anonymous.GetAsync($"/meets/{meet}/preparation/weigh-in", CancellationToken.None);
        string[] bodies =
        [
            await _anonymous.GetStringAsync($"/meets/{meet}", CancellationToken.None),
            await _anonymous.GetStringAsync($"/meets/{meet}/participations", CancellationToken.None),
        ];

        // Assert
        weighIn.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        foreach (string body in bodies)
        {
            body.ShouldNotContain("187.5");
        }
    }

    [Fact]
    public async Task GetWeighIn_ListsEachGroupInLotOrder_AndLiftersWithoutAGroupApart()
    {
        // Arrange
        (string meet, List<(string Slug, decimal Limit)> lifters) = await ClosedMeetWithLiftersAsync(3);
        (await _operator.PostAsync($"/meets/{meet}/preparation/lots", null, CancellationToken.None)).EnsureSuccessStatusCode();
        (await _operator.PostAsync($"/meets/{meet}/preparation/groups/proposal", null, CancellationToken.None)).EnsureSuccessStatusCode();
        (await _operator.PutAsJsonAsync($"/meets/{meet}/preparation/lifters/group", new MoveLiftersCommand([lifters[2].Slug], null), CancellationToken.None)).EnsureSuccessStatusCode();

        // Act
        MeetWeighIn weighIn = await ReadAsync(_operator, meet);

        // Assert
        weighIn.Disciplines.ShouldBe([Discipline.Squat, Discipline.Bench, Discipline.Deadlift]);
        WeighInGroup group = weighIn.Groups.ShouldHaveSingleItem();
        group.Number.ShouldBe(1);
        group.Lifters.Select(l => l.AthleteSlug).ShouldBe([lifters[0].Slug, lifters[1].Slug], ignoreOrder: true);
        group.Lifters.Select(l => l.LotNo).ShouldBeInOrder();
        weighIn.Unplaced.ShouldHaveSingleItem().AthleteSlug.ShouldBe(lifters[2].Slug);
    }

    [Fact]
    public async Task WeighIn_ReturnsNotFound_ForAnAthleteWhoIsNotInTheMeet()
    {
        // Arrange
        (string meet, _) = await ClosedMeetWithLiftersAsync(1);
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string stranger = await NominationTestApi.CreateLifterAsync(_admin, clubId);

        // Act
        HttpResponseMessage response = await WeighInAsync(_operator, meet, stranger, new WeighInCommand(80m, []));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task GetWeighIn_ReturnsConflict_ForAnInternationalMeet()
    {
        // Arrange
        string meet = await NominationTestApi.CreateMeetAsync(_admin, opensInDays: null, isInternational: true);

        // Act
        HttpResponseMessage response = await _admin.GetAsync($"/meets/{meet}/preparation/weigh-in", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task GetWeighIn_LocksNoOpener_BeforeAnyoneIsCalled()
    {
        // Arrange
        (string meet, List<LiveLifter> lifters) = await RunningMeetAsync(groups: 1);

        // Act
        WeighInLifter lifter = await LifterAsync(meet, lifters[0]);

        // Assert
        ShouldBeFree(lifter);
    }

    [Theory]
    [InlineData("bar-ready")]
    [InlineData("marks")]
    [InlineData("skips")]
    public async Task GetWeighIn_LocksTheSavedOpenersOfTheGroup_OnceALifterIsCalledMarkedOrSkipped(string press)
    {
        // Arrange
        (string meet, List<LiveLifter> lifters) = await RunningMeetAsync(groups: 1);

        // Act
        await PressAsync(meet, press);

        // Assert
        ShouldBeLocked(await LifterAsync(meet, lifters[0]), platform: 1);
        ShouldBeLocked(await LifterAsync(meet, lifters[1]), platform: 1);
    }

    [Fact]
    public async Task GetWeighIn_LocksNoOpener_ForAWeightARackCorrectionOrAWithdrawal()
    {
        // Arrange
        (string meet, List<LiveLifter> lifters) = await RunningMeetAsync(groups: 1);
        int participationId = lifters[0].ParticipationId;

        // Act
        await PostAsync(meet, "requested-weights", new RequestWeightCommand(participationId, Discipline.Squat, 1, 102.5m));
        await PostAsync(meet, "corrections/rack", new CorrectRackCommand(participationId, RackSettings.None with { SquatRackHeight = 12 }, [RackSetting.SquatRackHeight]));
        await PostAsync(meet, "withdrawals", new ParticipantCommand(participationId));

        // Assert
        ShouldBeFree(await LifterAsync(meet, lifters[0]));
        ShouldBeFree(await LifterAsync(meet, lifters[1]));
    }

    [Fact]
    public async Task GetWeighIn_LocksTheOpenersOfALaterGroup_InTheSameSessionAndPlatform()
    {
        // Arrange
        (string meet, List<LiveLifter> lifters) = await RunningMeetAsync(groups: 2);

        // Act
        await PressAsync(meet, "bar-ready");

        // Assert
        ShouldBeLocked(await LifterAsync(meet, lifters[1]), platform: 1);
    }

    [Fact]
    public async Task GetWeighIn_LeavesTheSecondSessionFree_WhileTheFirstLifts()
    {
        // Arrange
        (string meet, List<LiveLifter> lifters) = await RunningMeetAsync(groups: 2);
        await MoveSecondGroupToItsOwnSessionAsync(meet);

        // Act
        await PressAsync(meet, "bar-ready");

        // Assert
        ShouldBeLocked(await LifterAsync(meet, lifters[0]), platform: 1);
        ShouldBeFree(await LifterAsync(meet, lifters[1]));
    }

    [Fact]
    public async Task GetWeighIn_LeavesAPlatformThatHasNotStartedFree_WhileAnotherLiftsInTheSameSession()
    {
        // Arrange
        (string meet, List<LiveLifter> lifters) = await RunningMeetAsync(groups: 2);
        PreparationSession session = (await PreparationTestApi.ReadAsync(_operator, meet)).Sessions.Single();
        await MoveGroupToANewPlatformAsync(meet, session.Groups[1].GroupId, session.SessionId);

        // Act
        await PressAsync(meet, "bar-ready");

        // Assert
        ShouldBeLocked(await LifterAsync(meet, lifters[0]), platform: 1);
        ShouldBeFree(await LifterAsync(meet, lifters[1]));
    }

    [Fact]
    public async Task GetWeighIn_FreesTheOpeners_WhenEveryPressIsUndone()
    {
        // Arrange
        (string meet, List<LiveLifter> lifters) = await RunningMeetAsync(groups: 1);
        await PressAsync(meet, "bar-ready");
        await PressAsync(meet, "marks");

        // Act
        await UndoAsync(meet);
        WeighInLifter afterOne = await LifterAsync(meet, lifters[0]);
        await UndoAsync(meet);
        WeighInLifter afterBoth = await LifterAsync(meet, lifters[0]);

        // Assert
        ShouldBeLocked(afterOne, platform: 1);
        ShouldBeFree(afterBoth);
    }

    [Fact]
    public async Task GetWeighIn_LocksOnlyTheLiftWithAFirstAttempt_WhenTheLifterIsMovedToASessionThatHasNotStarted()
    {
        // Arrange: the lifter marked takes the press along, and still starts nothing in the later session.
        (string meet, List<LiveLifter> lifters) = await RunningMeetAsync(groups: 2);
        int laterGroup = await MoveSecondGroupToItsOwnSessionAsync(meet);
        await PressAsync(meet, "marks");

        // Act
        await MoveLifterAsync(meet, lifters[0], laterGroup);

        // Assert
        ShouldBeFree(await LifterAsync(meet, lifters[0]), Discipline.Squat);
        ShouldBeFree(await LifterAsync(meet, lifters[1]));
    }

    [Theory]
    [InlineData("bar-ready")]
    [InlineData("skips")]
    public async Task GetWeighIn_LeavesALaterSessionFree_WhenALifterCalledInTheFirstIsMovedToIt(string press)
    {
        // Arrange
        (string meet, List<LiveLifter> lifters) = await RunningMeetAsync(groups: 2);
        int laterGroup = await MoveSecondGroupToItsOwnSessionAsync(meet);
        await PressAsync(meet, press);

        // Act
        await MoveLifterAsync(meet, lifters[0], laterGroup);

        // Assert
        ShouldBeFree(await LifterAsync(meet, lifters[0]));
        ShouldBeFree(await LifterAsync(meet, lifters[1]));
    }

    [Fact]
    public async Task GetWeighIn_LocksTheOpenersAtOnce_WhenTheLifterIsMovedIntoAStartedSession()
    {
        // Arrange
        (string meet, List<LiveLifter> lifters) = await RunningMeetAsync(groups: 2);
        int firstGroup = (await PreparationTestApi.ReadAsync(_operator, meet)).Sessions[0].Groups[0].GroupId;
        await MoveSecondGroupToItsOwnSessionAsync(meet);
        await PressAsync(meet, "bar-ready");

        // Act
        await MoveLifterAsync(meet, lifters[1], firstGroup);

        // Assert
        ShouldBeLocked(await LifterAsync(meet, lifters[1]), platform: 1);
    }

    [Fact]
    public async Task GetWeighIn_FreesAGroupMovedToAnotherPlatform_UntilTheFirstPressThere()
    {
        // Arrange
        (string meet, List<LiveLifter> lifters) = await RunningMeetAsync(groups: 1);
        await PressAsync(meet, "marks");
        int markedId = (await StoredAttemptsAsync(lifters)).ShouldHaveSingleItem();
        LiveLifter marked = lifters.Single(l => l.ParticipationId == markedId);
        LiveLifter other = lifters.Single(l => l.ParticipationId != markedId);
        PreparationSession session = (await PreparationTestApi.ReadAsync(_operator, meet)).Sessions.Single();

        // Act
        await MoveGroupToANewPlatformAsync(meet, session.Groups[0].GroupId, session.SessionId);
        WeighInLifter markedBefore = await LifterAsync(meet, marked);
        WeighInLifter otherBefore = await LifterAsync(meet, other);
        await PressAsync(meet, "bar-ready", platform: 2);

        // Assert
        ShouldBeFree(markedBefore, Discipline.Squat);
        ShouldBeFree(otherBefore);
        ShouldBeLocked(await LifterAsync(meet, other), platform: 2);
    }

    [Fact]
    public async Task GetWeighIn_LocksOnlyTheLiftWithAFirstAttempt_ForALifterWithoutAGroup()
    {
        // Arrange
        (string meet, List<LiveLifter> lifters) = await RunningMeetAsync(groups: 2);
        await PressAsync(meet, "marks");

        // Act
        await MoveLifterAsync(meet, lifters[0], groupId: null);

        // Assert
        ShouldBeFree(await LifterAsync(meet, lifters[0]), Discipline.Squat);
    }

    [Fact]
    public async Task GetWeighIn_LocksALiftWithAFirstAttemptTypedOnTheResultsPage()
    {
        // Arrange
        (string meet, List<LiveLifter> lifters) = await RunningMeetAsync(groups: 1);
        int meetId = await NominationTestApi.MeetIdAsync(_admin, meet);

        // Act
        HttpResponseMessage typed = await _admin.PutAsJsonAsync(
            $"/meets/{meetId}/participants/{lifters[0].ParticipationId}/attempts/{(int)Discipline.Bench}/1",
            new RecordAttemptCommand(60m, true),
            CancellationToken.None);

        // Assert
        typed.EnsureSuccessStatusCode();
        ShouldBeFree(await LifterAsync(meet, lifters[0]), Discipline.Bench);
        ShouldBeFree(await LifterAsync(meet, lifters[1]));
    }

    [Fact]
    public async Task GetWeighIn_KeepsTheLockWithoutAPlatform_AfterTheMeetsLastDay()
    {
        // Arrange
        (string meet, List<LiveLifter> lifters) = await RunningMeetAsync(groups: 1);
        await PressAsync(meet, "bar-ready");

        // Act
        await NominationTestApi.MoveMeetAsync(_admin, meet, startsInDays: -3);

        // Assert
        WeighInLifter lifter = (await ReadAsync(_admin, meet)).Groups.Single().Lifters.Single(l => l.AthleteSlug == lifters[0].Slug);
        lifter.LockedOpeners.ShouldBe([Discipline.Squat, Discipline.Bench, Discipline.Deadlift]);
        lifter.StartedPlatform.ShouldBeNull();
    }

    [Fact]
    public async Task WeighIn_SavesEveryOpener_ForALifterFirstWeighedInOnceTheSessionHasStarted()
    {
        // Arrange
        (string meet, List<LiveLifter> lifters) = await RunningMeetAsync(groups: 1);
        decimal bodyWeight = (await LifterAsync(meet, lifters[1])).BodyWeight!.Value;
        int meetId = await NominationTestApi.MeetIdAsync(_admin, meet);
        (await _admin.DeleteAsync($"/meets/{meetId}/participants/{lifters[1].ParticipationId}", CancellationToken.None)).EnsureSuccessStatusCode();
        await PressAsync(meet, "bar-ready");
        WeighInLifter waiting = await LifterAsync(meet, lifters[1]);

        // Act
        HttpResponseMessage response = await WeighInAsync(_operator, meet, lifters[1].Slug, new WeighInCommand(bodyWeight, [new(Discipline.Squat, 85m), new(Discipline.Bench, 55m)]));

        // Assert
        waiting.ParticipationId.ShouldBeNull();
        waiting.LockedOpeners.ShouldBeEmpty();
        waiting.StartedPlatform.ShouldBe(1);
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        WeighInLifter weighed = await LifterAsync(meet, lifters[1]);
        weighed.Openers.ShouldBe([new(Discipline.Squat, 85m), new(Discipline.Bench, 55m)]);
        weighed.LockedOpeners.ShouldBe([Discipline.Squat, Discipline.Bench]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WeighIn_KeepsLockedOpenersWithWhoAndWhen_AndSavesBodyWeight(bool sendsThemUnchanged)
    {
        // Arrange
        (string meet, List<LiveLifter> lifters) = await RunningMeetAsync(groups: 1);
        await PressAsync(meet, "bar-ready");
        WeighInLifter before = await LifterAsync(meet, lifters[0]);
        List<StoredOpener> stored = await StoredOpenersAsync(lifters[0]);

        // Act
        HttpResponseMessage response = await WeighInAsync(_admin, meet, lifters[0].Slug, new WeighInCommand(before.BodyWeight!.Value - 0.5m, sendsThemUnchanged ? before.Openers : []));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await LifterAsync(meet, lifters[0])).BodyWeight.ShouldBe(before.BodyWeight.Value - 0.5m);
        stored.Count.ShouldBe(3);
        stored.ShouldAllBe(o => o.ModifiedBy == TestSeedConstants.MeetOperatorUser.Username);
        (await StoredOpenersAsync(lifters[0])).ShouldBe(stored);
    }

    [Fact]
    public async Task WeighIn_RefusesAChangedLockedOpener_AndSavesNothing()
    {
        // Arrange
        (string meet, List<LiveLifter> lifters) = await RunningMeetAsync(groups: 1, [100m, 60m]);
        await PressAsync(meet, "bar-ready");
        WeighInLifter before = await LifterAsync(meet, lifters[0]);
        WeighInCommand command = new(before.BodyWeight!.Value - 0.5m, [new(Discipline.Squat, 100m), new(Discipline.Bench, 62.5m), new(Discipline.Deadlift, 120m)]);

        // Act
        HttpResponseMessage response = await WeighInAsync(_operator, meet, lifters[0].Slug, command);

        // Assert
        await PreparationTestApi.ShouldFailAsync(response, HttpStatusCode.Conflict, ErrorCodes.WeighInOpenersLocked);
        WeighInLifter after = await LifterAsync(meet, lifters[0]);
        after.BodyWeight.ShouldBe(before.BodyWeight);
        after.Openers.ShouldBe([new(Discipline.Squat, 100m), new(Discipline.Bench, 60m)]);
    }

    [Fact]
    public async Task WeighIn_RefusesTheBodyWeightFirst_WhenALockedOpenerIsChangedToo()
    {
        // Arrange
        (string meet, List<LiveLifter> lifters) = await RunningMeetAsync(groups: 1);
        await PressAsync(meet, "bar-ready");
        WeighInLifter before = await LifterAsync(meet, lifters[0]);

        // Act
        HttpResponseMessage response = await WeighInAsync(_operator, meet, lifters[0].Slug, new WeighInCommand(before.BodyWeight!.Value + 6m, [new(Discipline.Squat, 105m)]));

        // Assert
        await PreparationTestApi.ShouldFailAsync(response, HttpStatusCode.Conflict, ErrorCodes.MeetsOutsideRegisteredWeightClass);
    }

    [Fact]
    public async Task WeighIn_SavesAMissingOpener_BesideLockedOnes()
    {
        // Arrange
        (string meet, List<LiveLifter> lifters) = await RunningMeetAsync(groups: 1, [100m, 60m]);
        await PressAsync(meet, "bar-ready");
        WeighInLifter before = await LifterAsync(meet, lifters[0]);

        // Act
        HttpResponseMessage response = await WeighInAsync(_operator, meet, lifters[0].Slug, new WeighInCommand(before.BodyWeight!.Value, [new(Discipline.Deadlift, 120m)]));

        // Assert
        before.LockedOpeners.ShouldBe([Discipline.Squat, Discipline.Bench]);
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        WeighInLifter after = await LifterAsync(meet, lifters[0]);
        after.Openers.ShouldBe([new(Discipline.Squat, 100m), new(Discipline.Bench, 60m), new(Discipline.Deadlift, 120m)]);
        after.LockedOpeners.ShouldBe([Discipline.Squat, Discipline.Bench, Discipline.Deadlift]);
    }

    [Fact]
    public async Task WeighIn_ClearsAnOpenerLeftOut_WhileOnlyAnotherLiftIsLocked()
    {
        // Arrange
        (string meet, List<LiveLifter> lifters) = await RunningMeetAsync(groups: 2);
        await PressAsync(meet, "marks");
        await MoveLifterAsync(meet, lifters[0], groupId: null);
        decimal bodyWeight = (await LifterAsync(meet, lifters[0])).BodyWeight!.Value;

        // Act
        HttpResponseMessage response = await WeighInAsync(_operator, meet, lifters[0].Slug, new WeighInCommand(bodyWeight, [new(Discipline.Bench, 65m)]));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await LifterAsync(meet, lifters[0])).Openers.ShouldBe([new(Discipline.Squat, 100m), new(Discipline.Bench, 65m)]);
    }

    [Fact]
    public async Task WeighIn_LeavesTheOneFreeChangeAtTheTable_WhenAnOpenerIsChangedBeforeTheStart()
    {
        // Arrange
        (string meet, List<LiveLifter> lifters) = await RunningMeetAsync(groups: 1);
        WeighInLifter before = await LifterAsync(meet, lifters[0]);
        (await WeighInAsync(_operator, meet, lifters[0].Slug, new WeighInCommand(before.BodyWeight!.Value, [new(Discipline.Squat, 105m)]))).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage first = await _operator.PostAsJsonAsync(PlatformUrl(meet, 1, "requested-weights"), new RequestWeightCommand(lifters[0].ParticipationId, Discipline.Squat, 1, 107.5m), CancellationToken.None);
        HttpResponseMessage second = await _operator.PostAsJsonAsync(PlatformUrl(meet, 1, "requested-weights"), new RequestWeightCommand(lifters[0].ParticipationId, Discipline.Squat, 1, 110m), CancellationToken.None);

        // Assert
        first.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await PreparationTestApi.ShouldFailAsync(second, HttpStatusCode.Conflict, ErrorCodes.PlatformsWeightBreaksRule);
    }

    [Theory]
    [InlineData(105, true)]
    [InlineData(null, true)]
    [InlineData(100, false)]
    public async Task WeighIn_ChangesThePlatformsRowVersion_OnlyWhenASavedOpenerIsChangedOrCleared(int? squat, bool isChanged)
    {
        // Arrange
        (string meet, List<LiveLifter> lifters) = await RunningMeetAsync(groups: 1, [100m]);
        decimal bodyWeight = (await LifterAsync(meet, lifters[0])).BodyWeight!.Value;
        Platform before = await StoredPlatformAsync(meet);
        List<Opener> openers = squat is int weight ? [new(Discipline.Squat, weight), new(Discipline.Bench, 60m)] : [new(Discipline.Bench, 60m)];

        // Act
        HttpResponseMessage response = await WeighInAsync(_operator, meet, lifters[0].Slug, new WeighInCommand(bodyWeight - 0.5m, openers));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        Platform after = await StoredPlatformAsync(meet);
        after.RowVersion.SequenceEqual(before.RowVersion).ShouldBe(!isChanged);
        after.LastActionAt.ShouldBe(before.LastActionAt);
    }

    [Fact]
    public async Task WeighIn_ReturnsConflictAndSavesNothing_WhenAPressChangesThePlatformBetweenTheCheckAndTheSave()
    {
        // Arrange
        (string meet, List<LiveLifter> lifters) = await RunningMeetAsync(groups: 1);
        WeighInLifter before = await LifterAsync(meet, lifters[0]);
        WeighInCommand command = new(before.BodyWeight!.Value - 0.5m, [new(Discipline.Squat, 105m)]);
        Platform platform = await StoredPlatformAsync(meet);
        await using AsyncServiceScope scope = fixture.Factory!.Services.CreateAsyncScope();
        ResultsDbContext dbContext = scope.ServiceProvider.GetRequiredService<ResultsDbContext>();
        await using IDbContextTransaction press = await dbContext.Database.BeginTransactionAsync(CancellationToken.None);
        Platform held = await dbContext.Set<Platform>()
            .FromSql($"SELECT * FROM dbo.Platforms WITH (UPDLOCK) WHERE PlatformId = {platform.PlatformId}")
            .SingleAsync(CancellationToken.None);

        // Act: the save has read the platform and waits to write it when the press is committed.
        Task<HttpResponseMessage> saving = WeighInAsync(_operator, meet, lifters[0].Slug, command);
        await RegistrationRace.WaitUntilBlockingAsync(dbContext);
        held.BarReady(new LiftSlot(lifters[1].ParticipationId, Discipline.Squat, 1), DateTime.UtcNow);
        await dbContext.SaveChangesAsync(CancellationToken.None);
        await press.CommitAsync(CancellationToken.None);
        HttpResponseMessage response = await saving;

        // Assert
        await PreparationTestApi.ShouldFailAsync(response, HttpStatusCode.Conflict, ErrorCodes.PreparationChanged);
        WeighInLifter after = await LifterAsync(meet, lifters[0]);
        after.BodyWeight.ShouldBe(before.BodyWeight);
        after.Openers.ShouldBe(before.Openers);
    }

    [Fact]
    public async Task Read_GivesEachSessionItsGroupsAndAnnouncedTimes_TypedOrSuggested_WhileUnpublished()
    {
        // Arrange
        (string meet, _) = await ClosedMeetWithLiftersAsync(1);
        int platformId = await PreparationTestApi.AddPlatformAsync(_operator, meet);
        List<int> groups = await PreparationTestApi.AddGroupsAsync(_operator, meet, platformId, 3);
        PreparationSession first = (await PreparationTestApi.ReadAsync(_operator, meet)).Sessions[0];
        (await PreparationTestApi.ChangeSessionAsync(_operator, meet, first.SessionId, first.Day, new TimeOnly(9, 0))).EnsureSuccessStatusCode();

        // Act
        MeetWeighIn weighIn = await ReadAsync(_operator, meet);

        // Assert
        weighIn.Sessions.Select(s => (s.Number, s.Day)).ShouldBe([(1, first.Day), (2, first.Day)]);
        weighIn.Sessions[0].WeighInFrom.ShouldBe(first.Day.ToDateTime(new TimeOnly(9, 0)));
        weighIn.Sessions[0].WeighInTo.ShouldBe(first.Day.ToDateTime(new TimeOnly(10, 30)));
        weighIn.Sessions[0].StartsAt.ShouldBe(first.Day.ToDateTime(new TimeOnly(11, 0)));
        weighIn.Sessions[0].GroupIds.ShouldBe([groups[0], groups[1]]);
        weighIn.Sessions[1].StartsAt.ShouldBe(first.Day.ToDateTime(new TimeOnly(11, 30)));
        weighIn.Sessions[1].GroupIds.ShouldBe([groups[2]]);
    }

    [Fact]
    public async Task Read_GivesNoTimes_ForASessionWithoutAWeighInStart()
    {
        // Arrange
        (string meet, _) = await ClosedMeetWithLiftersAsync(1);
        int platformId = await PreparationTestApi.AddPlatformAsync(_operator, meet);
        await PreparationTestApi.AddGroupAsync(_operator, meet, platformId);

        // Act
        MeetWeighIn weighIn = await ReadAsync(_operator, meet);

        // Assert
        WeighInSession session = weighIn.Sessions.ShouldHaveSingleItem();
        session.WeighInFrom.ShouldBeNull();
        session.WeighInTo.ShouldBeNull();
        session.StartsAt.ShouldBeNull();
    }

    [Fact]
    public async Task Read_GivesEachGroupTheNumberOfItsPlatform()
    {
        // Arrange
        (string meet, _) = await ClosedMeetWithLiftersAsync(1);
        int firstPlatform = await PreparationTestApi.AddPlatformAsync(_operator, meet);
        int secondPlatform = await PreparationTestApi.AddPlatformAsync(_operator, meet);
        await PreparationTestApi.AddGroupAsync(_operator, meet, firstPlatform);
        await PreparationTestApi.AddGroupAsync(_operator, meet, secondPlatform);

        // Act
        MeetWeighIn weighIn = await ReadAsync(_operator, meet);

        // Assert
        weighIn.Groups.OrderBy(g => g.Number).Select(g => g.PlatformNumber).ShouldBe([1, 2]);
    }

    [Theory]
    [InlineData(101, "101,0")]
    [InlineData(57.25, "57,25")]
    public async Task WeighIn_Warns_ForAnOpenerThatIsNotAMultipleOfTwoAndAHalf(decimal squat, string written)
    {
        // Arrange
        (string meet, List<(string Slug, decimal Limit)> lifters) = await ClosedMeetWithLiftersAsync(1);

        // Act
        HttpResponseMessage response = await SendWeighInAsync(_operator, meet, lifters[0].Slug, Openers(lifters[0].Limit - 1m, squat, 60m, 120m));

        // Assert
        (await ShouldWarnAsync(response)).ShouldBe($"Hnébeygja: {written} er ekki margfeldi af 2,5 kg.");
    }

    [Fact]
    public async Task WeighIn_Warns_ForAMissingOpener()
    {
        // Arrange
        (string meet, List<(string Slug, decimal Limit)> lifters) = await ClosedMeetWithLiftersAsync(1);
        WeighInCommand command = new(lifters[0].Limit - 1m, [new(Discipline.Squat, 100m), new(Discipline.Deadlift, 120m)]);

        // Act
        HttpResponseMessage response = await SendWeighInAsync(_operator, meet, lifters[0].Slug, command);

        // Assert
        (await ShouldWarnAsync(response)).ShouldBe("Bekkpressa: opnun vantar.");
    }

    [Fact]
    public async Task WeighIn_Warns_ForAnOpenerAboveTheHeaviestRecord()
    {
        // Arrange
        (string meet, List<(string Slug, decimal Limit)> lifters) = await ClosedMeetWithLiftersAsync(1);

        // Act
        HttpResponseMessage response = await SendWeighInAsync(_operator, meet, lifters[0].Slug, Openers(lifters[0].Limit - 1m, 232.5m, 60m, 120m));

        // Assert
        (await ShouldWarnAsync(response)).ShouldBe("Hnébeygja: 232,5 er þyngra en þyngsta Íslandsmet í greininni, 230,0.");
    }

    [Fact]
    public async Task WeighIn_GivesEveryWarning_InLiftOrder()
    {
        // Arrange
        (string meet, List<(string Slug, decimal Limit)> lifters) = await ClosedMeetWithLiftersAsync(1);
        WeighInCommand command = new(lifters[0].Limit - 1m, [new(Discipline.Deadlift, 2575m), new(Discipline.Squat, 231m)]);

        // Act
        HttpResponseMessage response = await SendWeighInAsync(_operator, meet, lifters[0].Slug, command);

        // Assert
        (await ShouldWarnAsync(response)).ShouldBe(
            "Hnébeygja: 231,0 er ekki margfeldi af 2,5 kg. "
            + "Hnébeygja: 231,0 er þyngra en þyngsta Íslandsmet í greininni, 230,0. "
            + "Bekkpressa: opnun vantar. "
            + "Réttstöðulyfta: 2575,0 er þyngra en þyngsta Íslandsmet í greininni, 250,0.");
    }

    [Fact]
    public async Task WeighIn_GivesNoWarning_ForOpenersEqualToTheHeaviestRecords()
    {
        // Arrange
        (string meet, List<(string Slug, decimal Limit)> lifters) = await ClosedMeetWithLiftersAsync(1);

        // Act
        HttpResponseMessage response = await SendWeighInAsync(_operator, meet, lifters[0].Slug, Openers(lifters[0].Limit - 1m, 230m, 130m, 250m));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task WeighIn_SavesNothing_WhenAFirstWeighInIsSentWithoutConfirmed()
    {
        // Arrange
        (string meet, List<(string Slug, decimal Limit)> lifters) = await ClosedMeetWithLiftersAsync(1);

        // Act: "confirmed" is left out of the body altogether.
        HttpResponseMessage response = await _operator.PutAsJsonAsync(
            $"/meets/{meet}/preparation/weigh-in/{lifters[0].Slug}",
            new { bodyWeight = lifters[0].Limit - 1m, openers = Array.Empty<Opener>() },
            CancellationToken.None);

        // Assert
        await ShouldWarnAsync(response);
        WeighInLifter lifter = (await ReadAsync(_operator, meet)).Unplaced.ShouldHaveSingleItem();
        lifter.ParticipationId.ShouldBeNull();
        lifter.Openers.ShouldBeEmpty();
    }

    [Fact]
    public async Task WeighIn_SavesNothing_WhenACorrectionIsSentWithoutConfirmed()
    {
        // Arrange
        (string meet, List<(string Slug, decimal Limit)> lifters) = await ClosedMeetWithLiftersAsync(1);
        (string slug, decimal limit) = lifters[0];
        (await SendWeighInAsync(_operator, meet, slug, Openers(limit - 1m, 100m, 60m, 120m))).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await SendWeighInAsync(_operator, meet, slug, new WeighInCommand(limit - 2m, [new(Discipline.Squat, 105m)]));

        // Assert
        await ShouldWarnAsync(response);
        WeighInLifter lifter = (await ReadAsync(_operator, meet)).Unplaced.ShouldHaveSingleItem();
        lifter.BodyWeight.ShouldBe(limit - 1m);
        lifter.Openers.ShouldBe([new(Discipline.Squat, 100m), new(Discipline.Bench, 60m), new(Discipline.Deadlift, 120m)]);
    }

    [Fact]
    public async Task WeighIn_Saves_WhenTheWarningIsConfirmed()
    {
        // Arrange
        (string meet, List<(string Slug, decimal Limit)> lifters) = await ClosedMeetWithLiftersAsync(1);
        (string slug, decimal limit) = lifters[0];
        WeighInCommand command = new(limit - 1m, [new(Discipline.Squat, 2575m), new(Discipline.Bench, 61m)], Confirmed: true);

        // Act
        HttpResponseMessage response = await SendWeighInAsync(_operator, meet, slug, command);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        WeighInLifter lifter = (await ReadAsync(_operator, meet)).Unplaced.ShouldHaveSingleItem();
        lifter.BodyWeight.ShouldBe(limit - 1m);
        lifter.Openers.ShouldBe([new(Discipline.Squat, 2575m), new(Discipline.Bench, 61m)]);
    }

    [Fact]
    public async Task WeighIn_JudgesAWoman_ByTheWomensRecords()
    {
        // Arrange
        CreateAthleteCommand athlete = new CreateAthleteCommandBuilder().WithGender("f").Build();
        HttpResponseMessage created = await _admin.PostAsJsonAsync("/athletes", athlete, CancellationToken.None);
        created.EnsureSuccessStatusCode();
        List<AthleteSummary>? athletes = await _admin.GetFromJsonAsync<List<AthleteSummary>>("/athletes", CancellationToken.None);
        string slug = athletes!.Single(a => a.Name == $"{athlete.FirstName} {athlete.LastName}").Slug!;
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        (await NominationTestApi.WeighInAsync(_admin, meet, slug, 62m)).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await SendWeighInAsync(_operator, meet, slug, Openers(62m, 122.5m, 60m, 120m));

        // Assert
        (await ShouldWarnAsync(response)).ShouldBe("Hnébeygja: 122,5 er þyngra en þyngsta Íslandsmet í greininni, 120,0.");
    }

    [Fact]
    public async Task WeighIn_JudgesAClassicMeet_ByTheClassicRecords_AndGivesNoLimitWithoutOne()
    {
        // Arrange
        CreateMeetCommand command = new CreateMeetCommandBuilder()
            .WithStartDate(NominationTestApi.Today.AddDays(10))
            .WithIsRaw(true)
            .Build();
        HttpResponseMessage created = await _admin.PostAsJsonAsync("/meets", command, CancellationToken.None);
        created.EnsureSuccessStatusCode();
        string meet = created.Headers.Location!.ToString().TrimStart('/');
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string slug = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        (await NominationTestApi.WeighInAsync(_admin, meet, slug, 80m)).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await SendWeighInAsync(_operator, meet, slug, Openers(80m, 197.5m, 500m, 500m));

        // Assert
        (await ShouldWarnAsync(response)).ShouldBe("Hnébeygja: 197,5 er þyngra en þyngsta Íslandsmet í greininni, 195,0.");
    }

    [Theory]
    [InlineData(BenchpressMeetTypeId, Discipline.Bench, "Bekkpressa")]
    [InlineData(DeadliftMeetTypeId, Discipline.Deadlift, "Réttstöðulyfta")]
    public async Task WeighIn_CountsARecordOfTheSingleLift(int meetTypeId, Discipline discipline, string liftName)
    {
        // Arrange
        await using SingleLiftRecord record = await SingleLiftRecord.SetAsync(fixture, meetTypeId, discipline, 300m);
        (string meet, List<(string Slug, decimal Limit)> lifters) = await ClosedMeetWithLiftersAsync(1);
        (string slug, decimal limit) = lifters[0];
        WeighInCommand Command(decimal weight) => discipline == Discipline.Bench
            ? Openers(limit - 1m, 100m, weight, 120m)
            : Openers(limit - 1m, 100m, 60m, weight);

        // Act
        HttpResponseMessage above = await SendWeighInAsync(_operator, meet, slug, Command(302.5m));
        HttpResponseMessage equal = await SendWeighInAsync(_operator, meet, slug, Command(300m));

        // Assert
        (await ShouldWarnAsync(above)).ShouldBe($"{liftName}: 302,5 er þyngra en þyngsta Íslandsmet í greininni, 300,0.");
        equal.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WeighIn_GivesNoWarning_ForALockedOpener(bool sendsThemUnchanged)
    {
        // Arrange
        (string meet, List<LiveLifter> lifters) = await RunningMeetAsync(groups: 1, [2576m, 60m, 120m]);
        await PressAsync(meet, "bar-ready");
        WeighInLifter before = await LifterAsync(meet, lifters[0]);
        WeighInCommand command = new(before.BodyWeight!.Value - 0.5m, sendsThemUnchanged ? before.Openers : []);

        // Act
        HttpResponseMessage response = await SendWeighInAsync(_operator, meet, lifters[0].Slug, command);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task WeighIn_GivesNoWarning_ForALiftWithAnAttemptInRoundOne()
    {
        // Arrange: the lifter lifts in the bench press without having had an opener saved.
        (string meet, List<LiveLifter> lifters) = await RunningMeetAsync(groups: 1, [100m]);
        int meetId = await NominationTestApi.MeetIdAsync(_admin, meet);
        (await _admin.PutAsJsonAsync(
            $"/meets/{meetId}/participants/{lifters[0].ParticipationId}/attempts/{(int)Discipline.Bench}/1",
            new RecordAttemptCommand(60m, true),
            CancellationToken.None)).EnsureSuccessStatusCode();
        WeighInLifter before = await LifterAsync(meet, lifters[0]);

        // Act
        HttpResponseMessage response = await SendWeighInAsync(_operator, meet, lifters[0].Slug, new WeighInCommand(before.BodyWeight!.Value, [new(Discipline.Squat, 100m)]));

        // Assert
        (await ShouldWarnAsync(response)).ShouldBe("Réttstöðulyfta: opnun vantar.");
    }

    [Theory]
    [InlineData(5, 100, HttpStatusCode.Conflict, ErrorCodes.MeetsOutsideRegisteredWeightClass)]
    [InlineData(-1, 0, HttpStatusCode.BadRequest, ErrorCodes.WeighInOpenerMustBePositive)]
    public async Task WeighIn_RefusesBeforeItWarns(int overLimit, int squat, HttpStatusCode status, string code)
    {
        // Arrange: the other two openers are missing.
        (string meet, List<(string Slug, decimal Limit)> lifters) = await ClosedMeetWithLiftersAsync(1);
        WeighInCommand command = new(lifters[0].Limit + overLimit, [new(Discipline.Squat, squat)]);

        // Act
        HttpResponseMessage response = await SendWeighInAsync(_operator, meet, lifters[0].Slug, command);

        // Assert
        await PreparationTestApi.ShouldFailAsync(response, status, code);
    }

    [Fact]
    public async Task WeighIn_RefusesAChangedLockedOpener_BeforeItWarns()
    {
        // Arrange: the deadlift opener is missing.
        (string meet, List<LiveLifter> lifters) = await RunningMeetAsync(groups: 1, [100m, 60m]);
        await PressAsync(meet, "bar-ready");
        WeighInLifter before = await LifterAsync(meet, lifters[0]);

        // Act
        HttpResponseMessage response = await SendWeighInAsync(_operator, meet, lifters[0].Slug, new WeighInCommand(before.BodyWeight!.Value, [new(Discipline.Squat, 105m)]));

        // Assert
        await PreparationTestApi.ShouldFailAsync(response, HttpStatusCode.Conflict, ErrorCodes.WeighInOpenersLocked);
    }

    [Theory]
    [InlineData(-2, 100d, 60d, 120d)]
    [InlineData(-1, 102.5d, 60d, 120d)]
    [InlineData(-1, 100d, null, 120d)]
    [InlineData(-1, 100d, 60d, null)]
    public async Task WeighIn_RefusesAStaleForm_WhenTheSavedBodyWeightOrAnOpenerHasChanged(int overLimit, double squat, double? bench, double? deadlift)
    {
        // Arrange
        (string meet, List<(string Slug, decimal Limit)> lifters) = await ClosedMeetWithLiftersAsync(1);
        (string slug, decimal limit) = lifters[0];
        (await WeighInAsync(_operator, meet, slug, Openers(limit - 1m, 100m, 60m, 120m))).EnsureSuccessStatusCode();
        WeighInSeen seen = Seen(await OnlyLifterAsync(meet));
        List<Opener> changed = [new(Discipline.Squat, (decimal)squat)];

        if (bench is double b)
        {
            changed.Add(new(Discipline.Bench, (decimal)b));
        }

        if (deadlift is double d)
        {
            changed.Add(new(Discipline.Deadlift, (decimal)d));
        }

        (await WeighInAsync(_operator, meet, slug, new WeighInCommand(limit + overLimit, changed))).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await WeighInAsync(_operator, meet, slug, Openers(limit - 3m, 110m, 70m, 130m) with { Seen = seen });

        // Assert
        await PreparationTestApi.ShouldFailAsync(response, HttpStatusCode.Conflict, ErrorCodes.WeighInChanged);
        WeighInLifter after = await OnlyLifterAsync(meet);
        after.BodyWeight.ShouldBe(limit + overLimit);
        after.Openers.ShouldBe(changed);
    }

    [Fact]
    public async Task WeighIn_RefusesAStaleForm_WhenAMissingOpenerHasBeenSaved()
    {
        // Arrange
        (string meet, List<(string Slug, decimal Limit)> lifters) = await ClosedMeetWithLiftersAsync(1);
        (string slug, decimal limit) = lifters[0];
        (await WeighInAsync(_operator, meet, slug, new WeighInCommand(limit - 1m, [new(Discipline.Squat, 100m)]))).EnsureSuccessStatusCode();
        WeighInSeen seen = Seen(await OnlyLifterAsync(meet));
        (await WeighInAsync(_operator, meet, slug, Openers(limit - 1m, 100m, 60m, 120m))).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await WeighInAsync(_operator, meet, slug, new WeighInCommand(limit - 1m, [new(Discipline.Squat, 105m)], Seen: seen));

        // Assert
        await PreparationTestApi.ShouldFailAsync(response, HttpStatusCode.Conflict, ErrorCodes.WeighInChanged);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WeighIn_RefusesAStaleForm_WhenTheLifterWasFirstWeighedInElsewhere(bool onTheResultsPage)
    {
        // Arrange
        (string meet, List<(string Slug, decimal Limit)> lifters) = await ClosedMeetWithLiftersAsync(1);
        (string slug, decimal limit) = lifters[0];
        WeighInSeen seen = Seen(await OnlyLifterAsync(meet));
        HttpResponseMessage elsewhere = onTheResultsPage
            ? await NominationTestApi.WeighInAsync(_admin, meet, slug, limit - 1m)
            : await WeighInAsync(_operator, meet, slug, new WeighInCommand(limit - 1m, []));
        elsewhere.EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await WeighInAsync(_operator, meet, slug, Openers(limit - 2m, 100m, 60m, 120m) with { Seen = seen });

        // Assert
        seen.BodyWeight.ShouldBeNull();
        await PreparationTestApi.ShouldFailAsync(response, HttpStatusCode.Conflict, ErrorCodes.WeighInChanged);
        WeighInLifter after = await OnlyLifterAsync(meet);
        after.BodyWeight.ShouldBe(limit - 1m);
        after.Openers.ShouldBeEmpty();
    }

    [Fact]
    public async Task WeighIn_RefusesAStaleForm_WhenTheLifterIsNoLongerWeighedIn()
    {
        // Arrange
        (string meet, List<(string Slug, decimal Limit)> lifters) = await ClosedMeetWithLiftersAsync(1);
        (string slug, decimal limit) = lifters[0];
        WeighInCommand command = Openers(limit - 1m, 100m, 60m, 120m);
        (await WeighInAsync(_operator, meet, slug, command)).EnsureSuccessStatusCode();
        WeighInLifter weighed = await OnlyLifterAsync(meet);
        int meetId = await NominationTestApi.MeetIdAsync(_admin, meet);
        (await _admin.DeleteAsync($"/meets/{meetId}/participants/{weighed.ParticipationId}", CancellationToken.None)).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await WeighInAsync(_operator, meet, slug, command with { Seen = Seen(weighed) });

        // Assert
        await PreparationTestApi.ShouldFailAsync(response, HttpStatusCode.Conflict, ErrorCodes.WeighInChanged);
        (await OnlyLifterAsync(meet)).ParticipationId.ShouldBeNull();
    }

    [Fact]
    public async Task WeighIn_Saves_WhenTheWeighInIsAsTheFormReadIt_WhateverTheOrderOfTheOpeners()
    {
        // Arrange
        (string meet, List<(string Slug, decimal Limit)> lifters) = await ClosedMeetWithLiftersAsync(1);
        (string slug, decimal limit) = lifters[0];
        (await WeighInAsync(_operator, meet, slug, Openers(limit - 1m, 100m, 60m, 120m))).EnsureSuccessStatusCode();
        WeighInLifter before = await OnlyLifterAsync(meet);
        WeighInSeen seen = new(before.BodyWeight, [.. before.Openers.Reverse()]);

        // Act
        HttpResponseMessage response = await WeighInAsync(_operator, meet, slug, Openers(limit - 2m, 105m, 65m, 125m) with { Seen = seen });

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        WeighInLifter after = await OnlyLifterAsync(meet);
        after.BodyWeight.ShouldBe(limit - 2m);
        after.Openers.ShouldBe([new(Discipline.Squat, 105m), new(Discipline.Bench, 65m), new(Discipline.Deadlift, 125m)]);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(0.004)]
    [InlineData(0.005)]
    public async Task WeighIn_AcceptsARepeatedSave_WhenTheAnswerToTheFirstWasLost(double beyondTwoDecimals)
    {
        // Arrange: body weights are stored with two decimals.
        (string meet, List<(string Slug, decimal Limit)> lifters) = await ClosedMeetWithLiftersAsync(1);
        (string slug, decimal limit) = lifters[0];
        WeighInCommand command = Openers(limit - 1m + (decimal)beyondTwoDecimals, 100m, 60m, 120m) with { Seen = Seen(await OnlyLifterAsync(meet)) };
        (await SendWeighInAsync(_operator, meet, slug, command)).EnsureSuccessStatusCode();
        WeighInLifter saved = await OnlyLifterAsync(meet);

        // Act
        HttpResponseMessage response = await SendWeighInAsync(_operator, meet, slug, command);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        WeighInLifter after = await OnlyLifterAsync(meet);
        after.ParticipationId.ShouldBe(saved.ParticipationId);
        after.BodyWeight.ShouldBe(saved.BodyWeight);
        after.Openers.ShouldBe(saved.Openers);
    }

    [Fact]
    public async Task WeighIn_StillWarns_WhenARepeatedSaveIsNotConfirmed()
    {
        // Arrange
        (string meet, List<(string Slug, decimal Limit)> lifters) = await ClosedMeetWithLiftersAsync(1);
        (string slug, decimal limit) = lifters[0];
        WeighInCommand command = new(limit - 1m, [new(Discipline.Squat, 100m), new(Discipline.Bench, 60m)], Seen: Seen(await OnlyLifterAsync(meet)));
        (await WeighInAsync(_operator, meet, slug, command)).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await SendWeighInAsync(_operator, meet, slug, command);

        // Assert
        (await ShouldWarnAsync(response)).ShouldBe("Réttstöðulyfta: opnun vantar.");
    }

    [Fact]
    public async Task WeighIn_SavesOverAChangedWeighIn_WithoutSeen()
    {
        // Arrange
        (string meet, List<(string Slug, decimal Limit)> lifters) = await ClosedMeetWithLiftersAsync(1);
        (string slug, decimal limit) = lifters[0];
        (await SendWeighInAsync(_operator, meet, slug, Openers(limit - 1m, 100m, 60m, 120m))).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await SendWeighInAsync(_operator, meet, slug, Openers(limit - 2m, 105m, 60m, 120m) with { Seen = null });

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await OnlyLifterAsync(meet)).BodyWeight.ShouldBe(limit - 2m);
    }

    [Fact]
    public async Task WeighIn_IgnoresALockedOpenerChangedOnTheOperatorScreen_WhenItIsLeftOut()
    {
        // Arrange
        (string meet, List<LiveLifter> lifters) = await RunningMeetAsync(groups: 1, [100m, 60m]);
        await PressAsync(meet, "bar-ready");
        WeighInLifter before = await LifterAsync(meet, lifters[0]);
        await PostAsync(meet, "requested-weights", new RequestWeightCommand(lifters[0].ParticipationId, Discipline.Bench, 1, 65m, Confirmed: true));

        // Act
        HttpResponseMessage response = await WeighInAsync(
            _operator,
            meet,
            lifters[0].Slug,
            new WeighInCommand(before.BodyWeight!.Value - 0.5m, [new(Discipline.Deadlift, 120m)], Seen: Seen(before)));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        WeighInLifter after = await LifterAsync(meet, lifters[0]);
        after.BodyWeight.ShouldBe(before.BodyWeight.Value - 0.5m);
        after.Openers.ShouldBe([new(Discipline.Squat, 100m), new(Discipline.Bench, 65m), new(Discipline.Deadlift, 120m)]);
    }

    [Theory]
    [InlineData(6, 105, ErrorCodes.MeetsOutsideRegisteredWeightClass)]
    [InlineData(0, 105, ErrorCodes.WeighInOpenersLocked)]
    [InlineData(0, 100, ErrorCodes.WeighInChanged)]
    public async Task WeighIn_RefusesInOrder_BodyWeightThenLockedOpenersThenChangedThenWarnings(int moreBodyWeight, int squat, string code)
    {
        // Arrange: the squat and bench openers are locked, the deadlift opener is missing and the body weight was read before it changed.
        (string meet, List<LiveLifter> lifters) = await RunningMeetAsync(groups: 1, [100m, 60m]);
        WeighInLifter seen = await LifterAsync(meet, lifters[0]);
        (await WeighInAsync(_operator, meet, lifters[0].Slug, new WeighInCommand(seen.BodyWeight!.Value - 1m, seen.Openers))).EnsureSuccessStatusCode();
        await PressAsync(meet, "bar-ready");
        WeighInCommand command = new(seen.BodyWeight.Value + moreBodyWeight, [new(Discipline.Squat, squat)], Seen: Seen(seen));

        // Act
        HttpResponseMessage response = await SendWeighInAsync(_operator, meet, lifters[0].Slug, command);

        // Assert
        await PreparationTestApi.ShouldFailAsync(response, HttpStatusCode.Conflict, code);
    }

    // Confirmed, so an opener the weigh-in warns about does not stop a save that is not about the warning.
    private static Task<HttpResponseMessage> WeighInAsync(HttpClient client, string meet, string athleteSlug, WeighInCommand command) =>
        SendWeighInAsync(client, meet, athleteSlug, command with { Confirmed = true });

    private static Task<HttpResponseMessage> SendWeighInAsync(HttpClient client, string meet, string athleteSlug, WeighInCommand command) =>
        client.PutAsJsonAsync($"/meets/{meet}/preparation/weigh-in/{athleteSlug}", command, CancellationToken.None);

    private static async Task<string> ShouldWarnAsync(HttpResponseMessage response)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        ErrorResponse error = (await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None))!;
        error.Code.ShouldBe(ErrorCodes.WeighInOpenersQuestionable);
        return error.Description;
    }

    private static WeighInCommand Openers(decimal bodyWeight, decimal squat, decimal bench, decimal deadlift) =>
        new(bodyWeight, [new(Discipline.Squat, squat), new(Discipline.Bench, bench), new(Discipline.Deadlift, deadlift)]);

    private static WeighInSeen Seen(WeighInLifter lifter) => new(lifter.BodyWeight, lifter.Openers);

    private static async Task<MeetWeighIn> ReadAsync(HttpClient client, string meet)
    {
        HttpResponseMessage response = await client.GetAsync($"/meets/{meet}/preparation/weigh-in", CancellationToken.None);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<MeetWeighIn>(CancellationToken.None))!;
    }

    private static async Task ShouldBeBadRequestAsync(HttpResponseMessage response, string code)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None))!.Code.ShouldBe(code);
    }

    private static string PlatformUrl(string meet, int platform, string action) => $"/meets/{meet}/platforms/{platform}/{action}";

    private static void ShouldBeLocked(WeighInLifter lifter, int platform)
    {
        lifter.LockedOpeners.ShouldBe([Discipline.Squat, Discipline.Bench, Discipline.Deadlift]);
        lifter.StartedPlatform.ShouldBe(platform);
    }

    // The session has not started: only the given lifts, which have an attempt in round 1, are locked.
    private static void ShouldBeFree(WeighInLifter lifter, params Discipline[] lifted)
    {
        lifter.Openers.Count.ShouldBe(3);
        lifter.LockedOpeners.ShouldBe(lifted);
        lifter.StartedPlatform.ShouldBeNull();
    }

    private async Task<(string Meet, List<LiveLifter> Lifters)> RunningMeetAsync(int groups, decimal[]? firstOpeners = null) =>
        await LivePlatformTestApi.RunningMeetAsync(_admin, _operator, [firstOpeners ?? [100m, 60m, 120m], [110m, 65m, 130m]], groups);

    private async Task<WeighInLifter> OnlyLifterAsync(string meet) =>
        (await ReadAsync(_operator, meet)).Unplaced.ShouldHaveSingleItem();

    private async Task<WeighInLifter> LifterAsync(string meet, LiveLifter lifter)
    {
        MeetWeighIn weighIn = await ReadAsync(_operator, meet);
        return weighIn.Groups.SelectMany(g => g.Lifters).Concat(weighIn.Unplaced).Single(l => l.AthleteSlug == lifter.Slug);
    }

    // "bar-ready", "marks" or "skips" for the platform's current lifter.
    private async Task PressAsync(string meet, string press, int platform = 1)
    {
        PlatformState state = (await _operator.GetFromJsonAsync<PlatformState>(PlatformUrl(meet, platform, string.Empty), CancellationToken.None))!;
        (int participationId, Discipline discipline, short round) = (state.Current!.ParticipationId, state.Position!.Discipline, state.Position.Round);

        if (press == "marks")
        {
            await PostAsync(meet, press, new MarkLiftCommand(participationId, discipline, round, true), platform);
        }
        else
        {
            await PostAsync(meet, press, new LiftCommand(participationId, discipline, round), platform);
        }
    }

    private async Task PostAsync<TCommand>(string meet, string action, TCommand command, int platform = 1) =>
        (await _operator.PostAsJsonAsync(PlatformUrl(meet, platform, action), command, CancellationToken.None)).EnsureSuccessStatusCode();

    private async Task UndoAsync(string meet) =>
        (await LivePlatformTestApi.UndoAsync(_operator, meet)).EnsureSuccessStatusCode();

    private async Task MoveLifterAsync(string meet, LiveLifter lifter, int? groupId) =>
        (await _operator.PutAsJsonAsync($"/meets/{meet}/preparation/lifters/group", new MoveLiftersCommand([lifter.Slug], groupId), CancellationToken.None)).EnsureSuccessStatusCode();

    private async Task<int> MoveSecondGroupToItsOwnSessionAsync(string meet)
    {
        PreparationGroup group = (await PreparationTestApi.ReadAsync(_operator, meet)).Sessions.Single().Groups[1];
        (await PreparationTestApi.ChangeGroupAsync(_operator, meet, group.GroupId, group.PlatformId, sessionId: null)).EnsureSuccessStatusCode();
        return group.GroupId;
    }

    private async Task MoveGroupToANewPlatformAsync(string meet, int groupId, int sessionId)
    {
        int platformId = await PreparationTestApi.AddPlatformAsync(_operator, meet);
        (await PreparationTestApi.ChangeGroupAsync(_operator, meet, groupId, platformId, sessionId)).EnsureSuccessStatusCode();
    }

    private async Task ExecuteSqlAsync(string sql)
    {
        await using AsyncServiceScope scope = fixture.Factory!.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ResultsDbContext>().Database.ExecuteSqlRawAsync(sql, CancellationToken.None);
    }

    private async Task<Platform> StoredPlatformAsync(string meet)
    {
        int meetId = await NominationTestApi.MeetIdAsync(_admin, meet);
        await using AsyncServiceScope scope = fixture.Factory!.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ResultsDbContext>().Set<Platform>().AsNoTracking().SingleAsync(p => p.MeetId == meetId, CancellationToken.None);
    }

    private async Task<List<int>> StoredAttemptsAsync(List<LiveLifter> lifters)
    {
        List<int> ids = [.. lifters.Select(l => l.ParticipationId)];
        await using AsyncServiceScope scope = fixture.Factory!.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ResultsDbContext>().Set<Attempt>()
            .Where(a => ids.Contains(a.ParticipationId))
            .Select(a => a.ParticipationId)
            .ToListAsync(CancellationToken.None);
    }

    private async Task<List<StoredOpener>> StoredOpenersAsync(LiveLifter lifter)
    {
        await using AsyncServiceScope scope = fixture.Factory!.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ResultsDbContext>().Set<RequestedWeight>()
            .Where(r => r.ParticipationId == lifter.ParticipationId)
            .OrderBy(r => r.Discipline)
            .Select(r => new StoredOpener(r.RequestedWeightId, r.Discipline, r.Weight, r.CreatedBy, r.CreatedOn, r.ModifiedBy, r.ModifiedOn))
            .ToListAsync(CancellationToken.None);
    }

    // A meet that takes no registrations, with one lifter weighed in on the results page.
    private async Task<(string Meet, string Lifter)> BenchMeetWithLifterAsync()
    {
        CreateMeetCommand command = new CreateMeetCommandBuilder()
            .WithStartDate(NominationTestApi.Today.AddDays(10))
            .WithMeetTypeId(BenchpressMeetTypeId)
            .Build();
        HttpResponseMessage created = await _admin.PostAsJsonAsync("/meets", command, CancellationToken.None);
        created.EnsureSuccessStatusCode();
        string meet = created.Headers.Location!.ToString().TrimStart('/');
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        (await NominationTestApi.WeighInAsync(_admin, meet, lifter, 80m)).EnsureSuccessStatusCode();
        return (meet, lifter);
    }

    // Lifters registered while registration was open; the meet is then moved so registration has closed.
    private async Task<(string Meet, List<(string Slug, decimal Limit)> Lifters)> ClosedMeetWithLiftersAsync(int count)
    {
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        List<(string Slug, decimal Limit)> lifters = [];

        for (int i = 0; i < count; i++)
        {
            string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
            (_, decimal limit) = await NominationTestApi.RegisterInClassAsync(_admin, meet, lifter);
            lifters.Add((lifter, limit));
        }

        await NominationTestApi.MoveMeetAsync(_admin, meet, startsInDays: 10);
        return (meet, lifters);
    }

    // A record of a meet of one lift, set by an attempt judged good in a meet with published results 20 days ago.
    private sealed class SingleLiftRecord(HttpClient client, int meetId, int participationId) : IAsyncDisposable
    {
        // Removing the participation removes its records, so they set no limit in another test.
        public async ValueTask DisposeAsync()
        {
            (await client.DeleteAsync($"/meets/{meetId}/participants/{participationId}", CancellationToken.None)).EnsureSuccessStatusCode();
            client.Dispose();
        }

        internal static async Task<SingleLiftRecord> SetAsync(CollectionFixture fixture, int meetTypeId, Discipline discipline, decimal weight)
        {
            (HttpClient client, RecordComputationChannel channel) = fixture.CreateAuthorizedHttpClientWithRecordComputation();
            int clubId = await ClubAdminTestApi.CreateClubAsync(client);
            string lifter = await NominationTestApi.CreateLifterAsync(client, clubId);
            CreateMeetCommand meet = new CreateMeetCommandBuilder()
                .WithStartDate(NominationTestApi.Today.AddDays(-20))
                .WithMeetTypeId(meetTypeId)
                .Build();
            HttpResponseMessage created = await client.PostAsJsonAsync("/meets", meet, CancellationToken.None);
            created.EnsureSuccessStatusCode();
            int meetId = await NominationTestApi.MeetIdAsync(client, created.Headers.Location!.ToString().TrimStart('/'));
            HttpResponseMessage participant = await client.PostAsJsonAsync($"/meets/{meetId}/participants", new AddParticipantCommand(lifter, 80m, "open"), CancellationToken.None);
            participant.EnsureSuccessStatusCode();
            int participationId = (await participant.Content.ReadFromJsonAsync<AddParticipantResponse>(CancellationToken.None))!.ParticipationId;
            (await client.PutAsJsonAsync(
                $"/meets/{meetId}/participants/{participationId}/attempts/{(int)discipline}/1",
                new RecordAttemptCommandBuilder().WithWeight(weight).WithGood(true).Build(),
                CancellationToken.None)).EnsureSuccessStatusCode();
            await channel.WaitUntilDrainedAsync(TestContext.Current.CancellationToken);
            return new SingleLiftRecord(client, meetId, participationId);
        }
    }

    private sealed record class StoredOpener(int Id, Discipline Discipline, decimal Weight, string CreatedBy, DateTime CreatedOn, string ModifiedBy, DateTime ModifiedOn);
}
