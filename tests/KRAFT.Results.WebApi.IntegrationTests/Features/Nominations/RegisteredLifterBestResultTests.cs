using System.Net;
using System.Net.Http.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.Features.Records.ComputeRecords;
using KRAFT.Results.WebApi.IntegrationTests.Builders;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.IntegrationTests.Features.Clubs.ClubAdmins;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Nominations;

// The best result in the class a lifter is listed under on "Skráðir keppendur" (DOMAIN.md § Registration vs competitor count).
[Collection(nameof(NominationsCollection))]
public sealed class RegisteredLifterBestResultTests(CollectionFixture fixture) : IAsyncLifetime
{
    private const decimal InHeavierClass = 90m;
    private const decimal InListedClass = 80m;

    private HttpClient _admin = null!;
    private HttpClient _visitor = null!;
    private RecordComputationChannel _channel = null!;

    public enum NotCounted
    {
        Disqualified,
        NoAttempts,
        UnpublishedResults,
        OtherEquipment,
        OtherWeightClass,
        OnMeetStartDate,
        AfterMeetStartDate,
    }

    private static DateOnly MeetOn => NominationTestApi.Today.AddDays(30);

    public ValueTask InitializeAsync()
    {
        (_admin, _channel) = fixture.CreateAuthorizedHttpClientWithRecordComputation();
        _visitor = fixture.Factory!.CreateClient();
        return ValueTask.CompletedTask;
    }

    public ValueTask DisposeAsync()
    {
        _admin.Dispose();
        _visitor.Dispose();

        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task ShowsHighestTotalOfLast12Months_WithoutYear()
    {
        // Arrange
        string lifter = await CreateLifterAsync();
        await CompeteAsync(lifter, MeetOn.AddMonths(-6), squat: 100m, bench: 60m, deadlift: 140m);
        await CompeteAsync(lifter, MeetOn.AddMonths(-3), squat: 120m, bench: 70m, deadlift: 160m);
        await CompeteAsync(lifter, MeetOn.AddMonths(-1), squat: 110m, bench: 60m, deadlift: 150m);
        string meet = await CreateListedMeetAsync(lifter);

        // Act
        MeetRegisteredLifter shown = await ReadLifterAsync(meet, lifter);

        // Assert
        shown.BestResult.ShouldBe(new MeetRegisteredLifterBestResult(350m, null));
    }

    [Fact]
    public async Task CountsMeetExactly12MonthsBefore_AsCurrent()
    {
        // Arrange
        string lifter = await CreateLifterAsync();
        await CompeteAsync(lifter, MeetOn.AddMonths(-12));
        string meet = await CreateListedMeetAsync(lifter);

        // Act
        MeetRegisteredLifter shown = await ReadLifterAsync(meet, lifter);

        // Assert
        shown.BestResult.ShouldBe(new MeetRegisteredLifterBestResult(300m, null));
    }

    [Fact]
    public async Task ShowsMeetADayMoreThan12MonthsBefore_AsOlderWithItsYear()
    {
        // Arrange
        string lifter = await CreateLifterAsync();
        DateOnly olderOn = MeetOn.AddMonths(-12).AddDays(-1);
        await CompeteAsync(lifter, olderOn);
        string meet = await CreateListedMeetAsync(lifter);

        // Act
        MeetRegisteredLifter shown = await ReadLifterAsync(meet, lifter);

        // Assert
        shown.BestResult.ShouldBe(new MeetRegisteredLifterBestResult(300m, olderOn.Year));
    }

    [Fact]
    public async Task ShowsHighestOlderResult_WithEarliestYearReachingIt()
    {
        // Arrange
        string lifter = await CreateLifterAsync();
        await CompeteAsync(lifter, MeetOn.AddYears(-4), squat: 120m, bench: 70m, deadlift: 160m);
        await CompeteAsync(lifter, MeetOn.AddYears(-3), squat: 100m, bench: 60m, deadlift: 140m);
        await CompeteAsync(lifter, MeetOn.AddYears(-2), squat: 120m, bench: 70m, deadlift: 160m);
        string meet = await CreateListedMeetAsync(lifter);

        // Act
        MeetRegisteredLifter shown = await ReadLifterAsync(meet, lifter);

        // Assert
        shown.BestResult.ShouldBe(new MeetRegisteredLifterBestResult(350m, MeetOn.AddYears(-4).Year));
    }

    [Fact]
    public async Task PrefersCurrentResult_OverHigherOlderOne()
    {
        // Arrange
        string lifter = await CreateLifterAsync();
        await CompeteAsync(lifter, MeetOn.AddYears(-2), squat: 200m, bench: 100m, deadlift: 200m);
        await CompeteAsync(lifter, MeetOn.AddMonths(-2));
        string meet = await CreateListedMeetAsync(lifter);

        // Act
        MeetRegisteredLifter shown = await ReadLifterAsync(meet, lifter);

        // Assert
        shown.BestResult.ShouldBe(new MeetRegisteredLifterBestResult(300m, null));
    }

    [Fact]
    public async Task CountsResultSetInAnotherAgeClass()
    {
        // Arrange
        string lifter = await CreateLifterAsync(new DateOnly(MeetOn.Year - 21, 1, 1));
        await CompeteAsync(lifter, MeetOn.AddMonths(-2), ageCategorySlug: "junior");
        string meet = await CreateListedMeetAsync(lifter);

        // Act
        MeetRegisteredLifter shown = await ReadLifterAsync(meet, lifter);

        // Assert
        shown.AgeCategorySlug.ShouldBe("open");
        shown.BestResult.ShouldBe(new MeetRegisteredLifterBestResult(300m, null));
    }

    [Theory]
    [InlineData(NotCounted.Disqualified)]
    [InlineData(NotCounted.NoAttempts)]
    [InlineData(NotCounted.UnpublishedResults)]
    [InlineData(NotCounted.OtherEquipment)]
    [InlineData(NotCounted.OtherWeightClass)]
    [InlineData(NotCounted.OnMeetStartDate)]
    [InlineData(NotCounted.AfterMeetStartDate)]
    public async Task HasNoResult_WhenOnlyParticipationDoesNotCount(NotCounted reason)
    {
        // Arrange
        string lifter = await CreateLifterAsync();
        DateOnly earlierOn = reason switch
        {
            NotCounted.OnMeetStartDate => MeetOn,
            NotCounted.AfterMeetStartDate => MeetOn.AddDays(1),
            _ => MeetOn.AddMonths(-2),
        };

        if (reason == NotCounted.Disqualified)
        {
            await BanAsync(lifter, earlierOn);
        }

        await CompeteAsync(
            lifter,
            earlierOn,
            bodyWeight: reason == NotCounted.OtherWeightClass ? InHeavierClass : InListedClass,
            isRaw: reason == NotCounted.OtherEquipment,
            publishedResults: reason != NotCounted.UnpublishedResults,
            withAttempts: reason != NotCounted.NoAttempts);
        string meet = await CreateListedMeetAsync(lifter);

        // Act
        MeetRegisteredLifter shown = await ReadLifterAsync(meet, lifter);

        // Assert
        shown.BestResult.ShouldBeNull();
    }

    [Fact]
    public async Task CountsResultsInSameEquipment_WhenMeetIsClassic()
    {
        // Arrange
        string lifter = await CreateLifterAsync();
        await CompeteAsync(lifter, MeetOn.AddMonths(-2), squat: 200m, bench: 100m, deadlift: 200m);
        await CompeteAsync(lifter, MeetOn.AddMonths(-1), isRaw: true);
        string meet = await CreateListedMeetAsync(lifter, isRaw: true);

        // Act
        MeetRegisteredLifter shown = await ReadLifterAsync(meet, lifter);

        // Assert
        shown.BestResult.ShouldBe(new MeetRegisteredLifterBestResult(300m, null));
    }

    [Theory]
    [InlineData((int)MeetCategory.Powerlifting, (int)MeetCategory.Powerlifting, 300)]
    [InlineData((int)MeetCategory.Powerlifting, (int)MeetCategory.Benchpress, null)]
    [InlineData((int)MeetCategory.Powerlifting, (int)MeetCategory.PushPull, null)]
    [InlineData((int)MeetCategory.Benchpress, (int)MeetCategory.Powerlifting, 60)]
    [InlineData((int)MeetCategory.Benchpress, (int)MeetCategory.Benchpress, 60)]
    [InlineData((int)MeetCategory.Benchpress, (int)MeetCategory.PushPull, 60)]
    [InlineData((int)MeetCategory.Benchpress, (int)MeetCategory.Deadlift, null)]
    [InlineData((int)MeetCategory.Deadlift, (int)MeetCategory.Powerlifting, 140)]
    [InlineData((int)MeetCategory.Deadlift, (int)MeetCategory.Deadlift, 140)]
    [InlineData((int)MeetCategory.Deadlift, (int)MeetCategory.PushPull, 140)]
    [InlineData((int)MeetCategory.Deadlift, (int)MeetCategory.Benchpress, null)]
    [InlineData((int)MeetCategory.PushPull, (int)MeetCategory.Powerlifting, 200)]
    [InlineData((int)MeetCategory.PushPull, (int)MeetCategory.PushPull, 200)]
    [InlineData((int)MeetCategory.PushPull, (int)MeetCategory.Benchpress, null)]
    [InlineData((int)MeetCategory.PushPull, (int)MeetCategory.Deadlift, null)]
    public async Task SumsTheLiftsTheMeetContests_FromMeetsContestingThemAll(int listedIn, int earlierIn, int? expected)
    {
        // Arrange
        string lifter = await CreateLifterAsync();
        await CompeteAsync(lifter, MeetOn.AddMonths(-2), category: (MeetCategory)earlierIn, squat: 100m, bench: 60m, deadlift: 140m);
        string meet = await CreateListedMeetAsync(lifter, category: (MeetCategory)listedIn);

        // Act
        MeetRegisteredLifter shown = await ReadLifterAsync(meet, lifter);

        // Assert
        shown.BestResult.ShouldBe(expected is int value ? new MeetRegisteredLifterBestResult(value, null) : null);
    }

    [Fact]
    public async Task UsesRegisteredClass_ForRowFromRegistration()
    {
        // Arrange
        string lifter = await CreateLifterAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        (_, decimal registeredLimit) = await NominationTestApi.RegisterInClassAsync(_admin, meet, lifter, classIndex: 1);
        await NominationTestApi.MoveMeetAsync(_admin, meet, startsInDays: 20);
        DateOnly earlierOn = NominationTestApi.Today.AddMonths(-2);
        await CompeteAsync(lifter, earlierOn, bodyWeight: registeredLimit - 1m, squat: 120m, bench: 70m, deadlift: 160m);
        await CompeteAsync(lifter, earlierOn, bodyWeight: InListedClass, squat: 200m, bench: 100m, deadlift: 200m);

        // Act
        MeetRegisteredLifter shown = await ReadLifterAsync(meet, lifter);

        // Assert
        shown.BestResult.ShouldBe(new MeetRegisteredLifterBestResult(350m, null));
    }

    [Fact]
    public async Task HasNoResult_WhenLifterNeverCompeted()
    {
        // Arrange
        string lifter = await CreateLifterAsync();
        string meet = await CreateListedMeetAsync(lifter);

        // Act
        MeetRegisteredLifter shown = await ReadLifterAsync(meet, lifter);

        // Assert
        shown.BestResult.ShouldBeNull();
    }

    private async Task<string> CreateLifterAsync(DateOnly? dateOfBirth = null)
    {
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        return await NominationTestApi.CreateLifterAsync(_admin, clubId, dateOfBirth);
    }

    // An upcoming meet that takes no registrations lists its participations; the lifter is weighed in to the listed class.
    private async Task<string> CreateListedMeetAsync(string lifter, MeetCategory category = MeetCategory.Powerlifting, bool isRaw = false)
    {
        CreateMeetCommand command = new CreateMeetCommandBuilder()
            .WithStartDate(MeetOn)
            .WithMeetTypeId((int)category)
            .WithIsRaw(isRaw)
            .Build();
        HttpResponseMessage response = await _admin.PostAsJsonAsync("/meets", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();
        string meet = response.Headers.Location!.ToString().TrimStart('/');
        (await NominationTestApi.WeighInAsync(_admin, meet, lifter, InListedClass, "open")).EnsureSuccessStatusCode();
        return meet;
    }

    private async Task CompeteAsync(
        string lifter,
        DateOnly meetOn,
        MeetCategory category = MeetCategory.Powerlifting,
        decimal squat = 100m,
        decimal bench = 60m,
        decimal deadlift = 140m,
        decimal bodyWeight = InListedClass,
        string? ageCategorySlug = null,
        bool isRaw = false,
        bool publishedResults = true,
        bool withAttempts = true)
    {
        CreateMeetCommand meetCommand = new CreateMeetCommandBuilder()
            .WithStartDate(meetOn)
            .WithMeetTypeId((int)category)
            .WithIsRaw(isRaw)
            .WithPublishedResults(publishedResults)
            .Build();
        HttpResponseMessage meetResponse = await _admin.PostAsJsonAsync("/meets", meetCommand, CancellationToken.None);
        meetResponse.EnsureSuccessStatusCode();
        int meetId = await NominationTestApi.MeetIdAsync(_admin, meetResponse.Headers.Location!.ToString().TrimStart('/'));

        HttpResponseMessage participantResponse = await _admin.PostAsJsonAsync(
            $"/meets/{meetId}/participants",
            new AddParticipantCommand(lifter, bodyWeight, ageCategorySlug),
            CancellationToken.None);
        participantResponse.EnsureSuccessStatusCode();
        int participationId = (await participantResponse.Content.ReadFromJsonAsync<AddParticipantResponse>(CancellationToken.None))!.ParticipationId;

        List<(Discipline Discipline, decimal Weight)> lifts = category.GetDisciplines()
            .Where(_ => withAttempts)
            .Select(d => (d, d switch
            {
                Discipline.Squat => squat,
                Discipline.Bench => bench,
                _ => deadlift,
            }))
            .ToList();

        foreach ((Discipline discipline, decimal weight) in lifts)
        {
            RecordAttemptCommand command = new RecordAttemptCommandBuilder().WithWeight(weight).WithGood(true).Build();
            HttpResponseMessage response = await _admin.PutAsJsonAsync(
                $"/meets/{meetId}/participants/{participationId}/attempts/{(int)discipline}/1",
                command,
                CancellationToken.None);
            response.EnsureSuccessStatusCode();
        }

        await _channel.WaitUntilDrainedAsync(TestContext.Current.CancellationToken);
    }

    // A lifter banned on the meet date is disqualified with every lift good; bans have no write endpoint.
    private Task BanAsync(string lifter, DateOnly on)
    {
        DateTime from = on.ToDateTime(TimeOnly.MinValue);
        DateTime to = on.AddDays(1).ToDateTime(TimeOnly.MinValue);
        return fixture.ExecuteSqlAsync(
            $"INSERT INTO Bans (AthleteId, FromDate, ToDate) SELECT AthleteId, {from}, {to} FROM Athletes WHERE Slug = {lifter}");
    }

    private async Task<MeetRegisteredLifter> ReadLifterAsync(string meet, string lifter)
    {
        HttpResponseMessage response = await _visitor.GetAsync($"/meets/{meet}/registered-lifters", CancellationToken.None);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        List<MeetRegisteredLifter> lifters = (await response.Content.ReadFromJsonAsync<List<MeetRegisteredLifter>>(CancellationToken.None))!;
        return lifters.Single(l => l.AthleteSlug == lifter);
    }
}
