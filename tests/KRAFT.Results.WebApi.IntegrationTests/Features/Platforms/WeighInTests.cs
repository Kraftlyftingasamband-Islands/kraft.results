using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.Contracts.Users;
using KRAFT.Results.Tests.Shared;
using KRAFT.Results.WebApi.Features.Attempts;
using KRAFT.Results.WebApi.Features.Nominations;
using KRAFT.Results.WebApi.Features.Participations;
using KRAFT.Results.WebApi.Features.Platforms;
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

[Collection(nameof(NominationsCollection))]
public sealed class WeighInTests(CollectionFixture fixture) : IAsyncLifetime
{
    private const int BenchpressMeetTypeId = 2;
    private const int DeadliftMeetTypeId = 3;

    private static readonly RackSettings FullSettings = new(8, SquatRackPosition.LeftIn, "Lyftir með belti", 5, 2, 10, "Fætur á kubbum");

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
    public async Task WeighIn_SavesBodyWeightOpenersAndSettings_ForARegisteredLifter()
    {
        // Arrange
        (string meet, List<(string Slug, decimal Limit)> lifters) = await ClosedMeetWithLiftersAsync(1);
        (string slug, decimal limit) = lifters[0];
        WeighInCommand command = new(limit - 1m, [new(Discipline.Squat, 100m), new(Discipline.Bench, 57.5m), new(Discipline.Deadlift, 120m)], FullSettings);

        // Act
        HttpResponseMessage response = await WeighInAsync(_operator, meet, slug, command);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        WeighInLifter lifter = (await ReadAsync(_operator, meet)).Unplaced.ShouldHaveSingleItem();
        lifter.ParticipationId.ShouldNotBeNull();
        lifter.BodyWeight.ShouldBe(limit - 1m);
        lifter.Openers.ShouldBe([new(Discipline.Squat, 100m), new(Discipline.Bench, 57.5m), new(Discipline.Deadlift, 120m)]);
        lifter.Settings.ShouldBe(FullSettings);
    }

    [Fact]
    public async Task WeighIn_SavesBodyWeightAlone_WhenNoOpenersOrSettingsAreGiven()
    {
        // Arrange
        (string meet, List<(string Slug, decimal Limit)> lifters) = await ClosedMeetWithLiftersAsync(1);

        // Act
        HttpResponseMessage response = await WeighInAsync(_operator, meet, lifters[0].Slug, new WeighInCommand(lifters[0].Limit - 1m, [], RackSettings.None));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        WeighInLifter lifter = (await ReadAsync(_operator, meet)).Unplaced.ShouldHaveSingleItem();
        lifter.BodyWeight.ShouldBe(lifters[0].Limit - 1m);
        lifter.Openers.ShouldBeEmpty();
        lifter.Settings.ShouldBe(RackSettings.None);
    }

    [Fact]
    public async Task WeighIn_RefusesABodyWeightOutsideTheRegisteredClass_AndSavesNothing()
    {
        // Arrange
        (string meet, List<(string Slug, decimal Limit)> lifters) = await ClosedMeetWithLiftersAsync(1);
        WeighInCommand command = new(lifters[0].Limit + 5m, [new(Discipline.Squat, 100m)], FullSettings);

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
    public async Task WeighIn_ReplacesBodyWeightOpenersAndSettings_OfAWeighedLifter()
    {
        // Arrange
        (string meet, List<(string Slug, decimal Limit)> lifters) = await ClosedMeetWithLiftersAsync(1);
        (string slug, decimal limit) = lifters[0];
        (await WeighInAsync(_operator, meet, slug, new WeighInCommand(limit - 1m, [new(Discipline.Squat, 100m), new(Discipline.Bench, 60m)], FullSettings))).EnsureSuccessStatusCode();
        RackSettings changed = FullSettings with { SquatRackHeight = 9, SquatNote = null, BenchBlocksCm = null };

        // Act
        HttpResponseMessage response = await WeighInAsync(_operator, meet, slug, new WeighInCommand(limit - 2m, [new(Discipline.Squat, 102.5m)], changed));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        WeighInLifter lifter = (await ReadAsync(_operator, meet)).Unplaced.ShouldHaveSingleItem();
        lifter.BodyWeight.ShouldBe(limit - 2m);
        lifter.Openers.ShouldBe([new(Discipline.Squat, 102.5m)]);
        lifter.Settings.ShouldBe(changed);
    }

    [Fact]
    public async Task WeighIn_RefusesAChangedBodyWeightOutsideTheRegisteredClass_AndKeepsTheSavedWeighIn()
    {
        // Arrange
        (string meet, List<(string Slug, decimal Limit)> lifters) = await ClosedMeetWithLiftersAsync(1);
        (string slug, decimal limit) = lifters[0];
        (await WeighInAsync(_operator, meet, slug, new WeighInCommand(limit - 1m, [new(Discipline.Squat, 100m)], RackSettings.None))).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await WeighInAsync(_operator, meet, slug, new WeighInCommand(limit + 5m, [new(Discipline.Squat, 110m)], FullSettings));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        WeighInLifter lifter = (await ReadAsync(_operator, meet)).Unplaced.ShouldHaveSingleItem();
        lifter.BodyWeight.ShouldBe(limit - 1m);
        lifter.Openers.ShouldBe([new(Discipline.Squat, 100m)]);
        lifter.Settings.ShouldBe(RackSettings.None);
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
        HttpResponseMessage response = await WeighInAsync(_operator, meet, slug, new WeighInCommand(limit - 1m, [new(Discipline.Deadlift, 150m)], RackSettings.None));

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
        (await WeighInAsync(_operator, meet, lifters[0].Slug, new WeighInCommand(lifters[0].Limit - 1m, [], RackSettings.None))).EnsureSuccessStatusCode();

        // Assert
        List<AwaitingWeighInLifter> awaiting = await NominationTestApi.ReadAwaitingWeighInAsync(_admin, meet);
        awaiting.ShouldHaveSingleItem().AthleteSlug.ShouldBe(lifters[1].Slug);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(100)]
    public async Task WeighIn_ReturnsBadRequest_ForARackSettingOutsideOneToNinetyNine(int height)
    {
        // Arrange
        (string meet, List<(string Slug, decimal Limit)> lifters) = await ClosedMeetWithLiftersAsync(1);
        WeighInCommand command = new(lifters[0].Limit - 1m, [], RackSettings.None with { BenchSafetyHeight = height });

        // Act
        HttpResponseMessage response = await WeighInAsync(_operator, meet, lifters[0].Slug, command);

        // Assert
        await ShouldBeBadRequestAsync(response, ErrorCodes.WeighInRackSettingOutOfRange);
        (await ReadAsync(_operator, meet)).Unplaced.ShouldHaveSingleItem().ParticipationId.ShouldBeNull();
    }

    [Fact]
    public async Task WeighIn_ReturnsBadRequest_ForAnUnknownSquatRackPosition()
    {
        // Arrange
        (string meet, List<(string Slug, decimal Limit)> lifters) = await ClosedMeetWithLiftersAsync(1);
        WeighInCommand command = new(lifters[0].Limit - 1m, [], RackSettings.None with { SquatRackPosition = (SquatRackPosition)7 });

        // Act
        HttpResponseMessage response = await WeighInAsync(_operator, meet, lifters[0].Slug, command);

        // Assert
        await ShouldBeBadRequestAsync(response, ErrorCodes.WeighInRackPositionUnknown);
    }

    [Fact]
    public async Task WeighIn_ReturnsBadRequest_ForANoteOfMoreThanOneHundredCharacters()
    {
        // Arrange
        (string meet, List<(string Slug, decimal Limit)> lifters) = await ClosedMeetWithLiftersAsync(1);
        WeighInCommand command = new(lifters[0].Limit - 1m, [], RackSettings.None with { SquatNote = new string('a', 101) });

        // Act
        HttpResponseMessage response = await WeighInAsync(_operator, meet, lifters[0].Slug, command);

        // Assert
        await ShouldBeBadRequestAsync(response, ErrorCodes.WeighInNoteTooLong);
    }

    [Fact]
    public async Task WeighIn_StoresABlankNoteAsNone()
    {
        // Arrange
        (string meet, List<(string Slug, decimal Limit)> lifters) = await ClosedMeetWithLiftersAsync(1);
        WeighInCommand command = new(lifters[0].Limit - 1m, [], RackSettings.None with { BenchNote = "   " });

        // Act
        (await WeighInAsync(_operator, meet, lifters[0].Slug, command)).EnsureSuccessStatusCode();

        // Assert
        (await ReadAsync(_operator, meet)).Unplaced.ShouldHaveSingleItem().Settings.BenchNote.ShouldBeNull();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-2.5)]
    public async Task WeighIn_ReturnsBadRequest_ForAnOpenerThatIsNotAboveZero(decimal weight)
    {
        // Arrange
        (string meet, List<(string Slug, decimal Limit)> lifters) = await ClosedMeetWithLiftersAsync(1);
        WeighInCommand command = new(lifters[0].Limit - 1m, [new(Discipline.Bench, weight)], RackSettings.None);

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
        WeighInCommand command = new(lifters[0].Limit - 1m, [new(Discipline.Bench, 60m), new(Discipline.Bench, 62.5m)], RackSettings.None);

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
        HttpResponseMessage response = await WeighInAsync(_admin, meet, lifter, new WeighInCommand(80m, [new(Discipline.Squat, 100m)], RackSettings.None));

        // Assert
        await ShouldBeBadRequestAsync(response, ErrorCodes.WeighInLiftNotContested);
    }

    [Fact]
    public async Task WeighIn_ReturnsBadRequest_ForASquatSettingInAMeetWithoutSquat()
    {
        // Arrange
        (string meet, string lifter) = await BenchMeetWithLifterAsync();

        // Act
        HttpResponseMessage response = await WeighInAsync(_admin, meet, lifter, new WeighInCommand(80m, [], RackSettings.None with { SquatRackHeight = 8 }));

        // Assert
        await ShouldBeBadRequestAsync(response, ErrorCodes.WeighInLiftNotContested);
    }

    [Fact]
    public async Task GetWeighIn_ListsOnlyTheLiftsTheMeetContests()
    {
        // Arrange
        (string meet, string lifter) = await BenchMeetWithLifterAsync();
        (await WeighInAsync(_admin, meet, lifter, new WeighInCommand(80m, [new(Discipline.Bench, 100m)], RackSettings.None with { BenchRackHeight = 4 }))).EnsureSuccessStatusCode();

        // Act
        MeetWeighIn weighIn = await ReadAsync(_admin, meet);

        // Assert
        weighIn.Disciplines.ShouldBe([Discipline.Bench]);
        WeighInLifter weighed = weighIn.Unplaced.ShouldHaveSingleItem();
        weighed.Openers.ShouldBe([new(Discipline.Bench, 100m)]);
        weighed.Settings.BenchRackHeight.ShouldBe(4);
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
        WeighInCommand command = new(limit - 1m, [new(Discipline.Squat, 100m), new(Discipline.Bench, 60m), new(Discipline.Deadlift, 120m)], FullSettings);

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
        (await WeighInAsync(_operator, meet, lifters[0].Slug, new WeighInCommand(lifters[0].Limit - 1m, [new(Discipline.Squat, 100m)], FullSettings))).EnsureSuccessStatusCode();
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
    public async Task RemoveParticipant_KeepsTheSettingsOnTheRegistration_AndTheWeighInShowsThem()
    {
        // Arrange
        (string meet, List<(string Slug, decimal Limit)> lifters) = await ClosedMeetWithLiftersAsync(1);
        (await WeighInAsync(_operator, meet, lifters[0].Slug, new WeighInCommand(lifters[0].Limit - 1m, [new(Discipline.Squat, 100m)], FullSettings))).EnsureSuccessStatusCode();

        // Act
        await RemoveOnlyLifterAsync(meet);

        // Assert
        WeighInLifter waiting = (await ReadAsync(_operator, meet)).Unplaced.ShouldHaveSingleItem();
        waiting.ParticipationId.ShouldBeNull();
        waiting.Openers.ShouldBeEmpty();
        waiting.Settings.ShouldBe(FullSettings);
    }

    [Fact]
    public async Task AddParticipant_CopiesTheRegistrationsSettings()
    {
        // Arrange
        (string meet, List<(string Slug, decimal Limit)> lifters) = await ClosedMeetWithLiftersAsync(1);
        (string slug, decimal limit) = lifters[0];
        (await WeighInAsync(_operator, meet, slug, new WeighInCommand(limit - 1m, [], FullSettings))).EnsureSuccessStatusCode();
        await RemoveOnlyLifterAsync(meet);

        // Act
        HttpResponseMessage response = await NominationTestApi.WeighInAsync(_admin, meet, slug, limit - 1m);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        WeighInLifter weighed = (await ReadAsync(_operator, meet)).Unplaced.ShouldHaveSingleItem();
        weighed.ParticipationId.ShouldNotBeNull();
        weighed.Settings.ShouldBe(FullSettings);
    }

    [Fact]
    public async Task AddParticipant_CopiesStoredSettings_OfALiftTheMeetNoLongerContests()
    {
        // Arrange
        (string meet, List<(string Slug, decimal Limit)> lifters) = await ClosedMeetWithLiftersAsync(1);
        (string slug, decimal limit) = lifters[0];
        (await WeighInAsync(_operator, meet, slug, new WeighInCommand(limit - 1m, [], FullSettings))).EnsureSuccessStatusCode();
        await RemoveOnlyLifterAsync(meet);
        await NominationTestApi.MoveMeetAsync(_admin, meet, startsInDays: 10, meetTypeId: BenchpressMeetTypeId);

        // Act
        HttpResponseMessage response = await NominationTestApi.WeighInAsync(_admin, meet, slug, limit - 1m);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        MeetWeighIn weighIn = await ReadAsync(_operator, meet);
        weighIn.Disciplines.ShouldBe([Discipline.Bench]);
        weighIn.Unplaced.ShouldHaveSingleItem().Settings.ShouldBe(FullSettings);
    }

    [Fact]
    public async Task AddParticipant_CopiesSettingsSavedOnTheRegistration_WhileTheLifterIsBeingAdded()
    {
        // Arrange
        (string meet, List<(string Slug, decimal Limit)> lifters) = await ClosedMeetWithLiftersAsync(1);
        (string slug, decimal limit) = lifters[0];
        LifterRackSettings settings = LifterRackSettings.Create(FullSettings, [Discipline.Squat, Discipline.Bench]).FromResult();

        // Act
        HttpResponseMessage response = await AddWhileRegistrationChangesAsync(meet, slug, limit - 1m, (registration, _) => registration.ChangeRackSettings(settings));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await ReadAsync(_operator, meet)).Unplaced.ShouldHaveSingleItem().Settings.ShouldBe(FullSettings);
    }

    [Fact]
    public async Task AddParticipant_ReturnsConflictAndSavesNothing_WhenTheRegistrationIsWithdrawnWhileTheLifterIsBeingAdded()
    {
        // Arrange
        (string meet, List<(string Slug, decimal Limit)> lifters) = await ClosedMeetWithLiftersAsync(1);
        (string slug, decimal limit) = lifters[0];

        // Act
        HttpResponseMessage response = await AddWhileRegistrationChangesAsync(meet, slug, limit - 1m, (registration, user) => registration.Withdraw(user, DateTime.UtcNow));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None))!.Code.ShouldBe("Meets.AthleteAlreadyRegistered");
        (await ReadAsync(_operator, meet)).Unplaced.ShouldBeEmpty();
    }

    [Fact]
    public async Task WeighIn_KeepsNoLiftOffOnBothRows_OfAWeighedLifter()
    {
        // Arrange
        (string meet, LiveLifter lifter, decimal bodyWeight) = await MeetWithALifterWithoutLiftOffAsync();
        RackSettings request = RackSettings.None with { BenchRackHeight = 8 };

        // Act
        (await WeighInAsync(_operator, meet, lifter.Slug, new WeighInCommand(bodyWeight, [], request))).EnsureSuccessStatusCode();
        RackSettings onParticipation = (await ReadGroupedLifterAsync(meet)).Settings;
        await RemoveAsync(meet, lifter.ParticipationId);
        RackSettings onRegistration = (await ReadGroupedLifterAsync(meet)).Settings;

        // Assert
        onParticipation.ShouldBe(request with { BenchLiftOff = false });
        onRegistration.ShouldBe(request with { BenchLiftOff = false });
    }

    [Fact]
    public async Task WeighIn_GivesTheRegistrationsNoLiftOff_ToALifterWeighedInForTheFirstTime()
    {
        // Arrange
        (string meet, LiveLifter lifter, decimal bodyWeight) = await MeetWithALifterWithoutLiftOffAsync();
        await RemoveAsync(meet, lifter.ParticipationId);

        // Act
        (await WeighInAsync(_operator, meet, lifter.Slug, new WeighInCommand(bodyWeight, [], RackSettings.None))).EnsureSuccessStatusCode();
        WeighInLifter weighed = await ReadGroupedLifterAsync(meet);
        await RemoveAsync(meet, weighed.ParticipationId!.Value);
        WeighInLifter waiting = await ReadGroupedLifterAsync(meet);

        // Assert
        weighed.Settings.BenchLiftOff.ShouldBeFalse();
        waiting.Settings.BenchLiftOff.ShouldBeFalse();
    }

    [Fact]
    public async Task WeighIn_GivesTheLiftOffSavedOnTheRegistration_WhileTheLifterIsBeingWeighedIn()
    {
        // Arrange
        (string meet, List<(string Slug, decimal Limit)> lifters) = await ClosedMeetWithLiftersAsync(1);
        (string slug, decimal limit) = lifters[0];
        LifterRackSettings noLiftOff = LifterRackSettings.Create(RackSettings.None with { BenchLiftOff = false }, [Discipline.Bench]).FromResult();

        // Act
        HttpResponseMessage response = await SendWhileRegistrationChangesAsync(
            meet,
            () => WeighInAsync(_operator, meet, slug, new WeighInCommand(limit - 1m, [], RackSettings.None)),
            (registration, _) => registration.ChangeRackSettings(noLiftOff));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await ReadAsync(_operator, meet)).Unplaced.ShouldHaveSingleItem().Settings.BenchLiftOff.ShouldBeFalse();
    }

    [Fact]
    public async Task WeighIn_IgnoresALiftOffInTheRequest()
    {
        // Arrange
        (string meet, List<(string Slug, decimal Limit)> lifters) = await ClosedMeetWithLiftersAsync(1);
        (string slug, decimal limit) = lifters[0];
        WeighInCommand command = new(limit - 1m, [], RackSettings.None with { BenchLiftOff = false });

        // Act
        (await WeighInAsync(_operator, meet, slug, command)).EnsureSuccessStatusCode();
        RackSettings first = (await ReadAsync(_operator, meet)).Unplaced.ShouldHaveSingleItem().Settings;
        (await WeighInAsync(_operator, meet, slug, command)).EnsureSuccessStatusCode();
        RackSettings corrected = (await ReadAsync(_operator, meet)).Unplaced.ShouldHaveSingleItem().Settings;

        // Assert
        first.BenchLiftOff.ShouldBeTrue();
        corrected.BenchLiftOff.ShouldBeTrue();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WeighIn_AcceptsAnyLiftOff_InAMeetWithoutTheBenchPress(bool liftOff)
    {
        // Arrange
        (string meet, string lifter) = await MeetWithLifterAsync(DeadliftMeetTypeId);

        // Act
        HttpResponseMessage response = await WeighInAsync(_admin, meet, lifter, new WeighInCommand(80m, [], RackSettings.None with { BenchLiftOff = liftOff }));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await ReadAsync(_admin, meet)).Unplaced.ShouldHaveSingleItem().Settings.ShouldBe(RackSettings.None);
    }

    [Fact]
    public async Task AddParticipant_CopiesTheRegistrationsNoLiftOff()
    {
        // Arrange
        (string meet, LiveLifter lifter, decimal bodyWeight) = await MeetWithALifterWithoutLiftOffAsync();
        await RemoveAsync(meet, lifter.ParticipationId);

        // Act
        HttpResponseMessage response = await NominationTestApi.WeighInAsync(_admin, meet, lifter.Slug, bodyWeight);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        WeighInLifter weighed = await ReadGroupedLifterAsync(meet);
        weighed.ParticipationId.ShouldNotBeNull();
        weighed.Settings.BenchLiftOff.ShouldBeFalse();
    }

    [Fact]
    public async Task AddParticipant_GivesNoSettings_ToALifterWithoutARegistration()
    {
        // Arrange & Act
        (string meet, _) = await BenchMeetWithLifterAsync();

        // Assert
        (await ReadAsync(_admin, meet)).Unplaced.ShouldHaveSingleItem().Settings.ShouldBe(RackSettings.None);
    }

    [Fact]
    public async Task WeighIn_ChangesTheSettingsOfBothRows_OfAWeighedLifter()
    {
        // Arrange
        (string meet, List<(string Slug, decimal Limit)> lifters) = await ClosedMeetWithLiftersAsync(1);
        (string slug, decimal limit) = lifters[0];
        (await WeighInAsync(_operator, meet, slug, new WeighInCommand(limit - 1m, [], FullSettings))).EnsureSuccessStatusCode();
        RackSettings changed = FullSettings with { SquatRackHeight = 9, SquatNote = null, BenchBlocksCm = null };

        // Act
        (await WeighInAsync(_operator, meet, slug, new WeighInCommand(limit - 1m, [], changed))).EnsureSuccessStatusCode();
        RackSettings onParticipation = (await ReadAsync(_operator, meet)).Unplaced.ShouldHaveSingleItem().Settings;
        await RemoveOnlyLifterAsync(meet);
        RackSettings onRegistration = (await ReadAsync(_operator, meet)).Unplaced.ShouldHaveSingleItem().Settings;

        // Assert
        onParticipation.ShouldBe(changed);
        onRegistration.ShouldBe(changed);
    }

    [Fact]
    public async Task WeighIn_LeavesTheRegistrationsChangeStampAlone_WhenItSavesSettings()
    {
        // Arrange
        (string meet, List<(string Slug, decimal Limit)> lifters) = await ClosedMeetWithLiftersAsync(1);
        int meetId = await NominationTestApi.MeetIdAsync(_admin, meet);

        // Act
        (await WeighInAsync(_operator, meet, lifters[0].Slug, new WeighInCommand(lifters[0].Limit - 1m, [], FullSettings))).EnsureSuccessStatusCode();

        // Assert
        await using AsyncServiceScope scope = fixture.Factory!.Services.CreateAsyncScope();
        ResultsDbContext dbContext = scope.ServiceProvider.GetRequiredService<ResultsDbContext>();
        Nomination registration = await dbContext.Set<Nomination>().AsNoTracking().SingleAsync(n => n.MeetId == meetId, CancellationToken.None);
        registration.SquatRackHeight.ShouldBe(FullSettings.SquatRackHeight);
        registration.ChangedOn.ShouldBeNull();
        registration.ChangedBy.ShouldBeNull();
    }

    [Fact]
    public async Task WeighIn_WithoutSettings_ClearsThoseOfTheRegistration()
    {
        // Arrange
        (string meet, List<(string Slug, decimal Limit)> lifters) = await ClosedMeetWithLiftersAsync(1);
        (string slug, decimal limit) = lifters[0];
        (await WeighInAsync(_operator, meet, slug, new WeighInCommand(limit - 1m, [], FullSettings))).EnsureSuccessStatusCode();
        await RemoveOnlyLifterAsync(meet);

        // Act
        (await WeighInAsync(_operator, meet, slug, new WeighInCommand(limit - 1m, [], RackSettings.None))).EnsureSuccessStatusCode();
        RackSettings onParticipation = (await ReadAsync(_operator, meet)).Unplaced.ShouldHaveSingleItem().Settings;
        await RemoveOnlyLifterAsync(meet);
        RackSettings onRegistration = (await ReadAsync(_operator, meet)).Unplaced.ShouldHaveSingleItem().Settings;

        // Assert
        onParticipation.ShouldBe(RackSettings.None);
        onRegistration.ShouldBe(RackSettings.None);
    }

    [Fact]
    public async Task WeighIn_CorrectsTheSettings_OfALifterWithoutARegistration()
    {
        // Arrange
        (string meet, string lifter) = await BenchMeetWithLifterAsync();
        (await WeighInAsync(_admin, meet, lifter, new WeighInCommand(80m, [], RackSettings.None with { BenchRackHeight = 4 }))).EnsureSuccessStatusCode();
        RackSettings changed = RackSettings.None with { BenchRackHeight = 5, BenchNote = "Fætur á kubbum" };

        // Act
        HttpResponseMessage response = await WeighInAsync(_admin, meet, lifter, new WeighInCommand(80m, [], changed));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await ReadAsync(_admin, meet)).Unplaced.ShouldHaveSingleItem().Settings.ShouldBe(changed);
    }

    [Fact]
    public async Task AnonymousReads_ReturnNoRequestedWeightOrSetting()
    {
        // Arrange
        (string meet, List<(string Slug, decimal Limit)> lifters) = await ClosedMeetWithLiftersAsync(1);
        const string Note = "Sérstök athugasemd hleðslufólks";
        (await WeighInAsync(_operator, meet, lifters[0].Slug, new WeighInCommand(lifters[0].Limit - 1m, [new(Discipline.Squat, 187.5m)], FullSettings with { BenchNote = Note }))).EnsureSuccessStatusCode();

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
            body.ShouldNotContain(Note);
            body.ShouldNotContain("187.5");
            body.ShouldNotContain("RackHeight", Case.Insensitive);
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
        HttpResponseMessage response = await WeighInAsync(_operator, meet, stranger, new WeighInCommand(80m, [], RackSettings.None));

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

    private static Task<HttpResponseMessage> WeighInAsync(HttpClient client, string meet, string athleteSlug, WeighInCommand command) =>
        client.PutAsJsonAsync($"/meets/{meet}/preparation/weigh-in/{athleteSlug}", command, CancellationToken.None);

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

    // Returns once another request waits for a lock the given context's transaction holds.
    private static async Task WaitUntilBlockingAsync(ResultsDbContext dbContext)
    {
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(30));

        while (await dbContext.Database.SqlQuery<int>($"SELECT COUNT(*) AS Value FROM sys.dm_exec_requests WHERE blocking_session_id = @@SPID").SingleAsync(timeout.Token) == 0)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(50), timeout.Token);
        }
    }

    // Adds the only registered lifter on the results page while the registration changes.
    private Task<HttpResponseMessage> AddWhileRegistrationChangesAsync(string meet, string slug, decimal bodyWeight, Action<Nomination, User> change) =>
        SendWhileRegistrationChangesAsync(meet, () => NominationTestApi.WeighInAsync(_admin, meet, slug, bodyWeight), change);

    // Sends the request while another transaction holds the row of the meet's only registration, and commits the change
    // to it once the request waits for that row.
    private async Task<HttpResponseMessage> SendWhileRegistrationChangesAsync(string meet, Func<Task<HttpResponseMessage>> send, Action<Nomination, User> change)
    {
        int meetId = await NominationTestApi.MeetIdAsync(_admin, meet);
        await using AsyncServiceScope scope = fixture.Factory!.Services.CreateAsyncScope();
        ResultsDbContext dbContext = scope.ServiceProvider.GetRequiredService<ResultsDbContext>();
        User user = await dbContext.Set<User>().FirstAsync(CancellationToken.None);
        await using IDbContextTransaction other = await dbContext.Database.BeginTransactionAsync(CancellationToken.None);
        Nomination registration = await dbContext.Set<Nomination>()
            .FromSql($"SELECT * FROM dbo.Nominations WITH (UPDLOCK) WHERE MeetId = {meetId}")
            .SingleAsync(CancellationToken.None);

        Task<HttpResponseMessage> sending = send();
        await WaitUntilBlockingAsync(dbContext);
        change(registration, user);
        await dbContext.SaveChangesAsync(CancellationToken.None);
        await other.CommitAsync(CancellationToken.None);
        return await sending;
    }

    private async Task RemoveOnlyLifterAsync(string meet)
    {
        int participationId = (await ReadAsync(_operator, meet)).Unplaced.ShouldHaveSingleItem().ParticipationId!.Value;
        await RemoveAsync(meet, participationId);
    }

    private async Task RemoveAsync(string meet, int participationId)
    {
        int meetId = await NominationTestApi.MeetIdAsync(_admin, meet);
        (await _admin.DeleteAsync($"/meets/{meetId}/participants/{participationId}", CancellationToken.None)).EnsureSuccessStatusCode();
    }

    private async Task<WeighInLifter> ReadGroupedLifterAsync(string meet) =>
        (await ReadAsync(_operator, meet)).Groups.ShouldHaveSingleItem().Lifters.ShouldHaveSingleItem();

    // A running meet whose only lifter, registered and weighed in, was set to "Nei" at the table.
    private async Task<(string Meet, LiveLifter Lifter, decimal BodyWeight)> MeetWithALifterWithoutLiftOffAsync()
    {
        (string meet, List<LiveLifter> lifters) = await LivePlatformTestApi.RunningMeetAsync(_admin, _operator, [[100m, 60m, 120m]], groups: 1);
        CorrectRackCommand command = new(lifters[0].ParticipationId, RackSettings.None with { BenchLiftOff = false });
        (await _operator.PostAsJsonAsync($"/meets/{meet}/platforms/1/corrections/rack", command, CancellationToken.None)).EnsureSuccessStatusCode();
        return (meet, lifters[0], (await ReadGroupedLifterAsync(meet)).BodyWeight!.Value);
    }

    private Task<(string Meet, string Lifter)> BenchMeetWithLifterAsync() => MeetWithLifterAsync(BenchpressMeetTypeId);

    // A meet that takes no registrations, with one lifter weighed in on the results page.
    private async Task<(string Meet, string Lifter)> MeetWithLifterAsync(int meetTypeId)
    {
        CreateMeetCommand command = new CreateMeetCommandBuilder()
            .WithStartDate(NominationTestApi.Today.AddDays(10))
            .WithMeetTypeId(meetTypeId)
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
}
