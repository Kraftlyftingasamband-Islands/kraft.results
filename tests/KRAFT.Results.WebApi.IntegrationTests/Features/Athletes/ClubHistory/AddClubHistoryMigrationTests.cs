using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Athletes.ClubHistory;

public sealed class AddClubHistoryMigrationTests(SqlServerFixture sqlServer) : IAsyncLifetime
{
    private const int ClubA = 1;
    private const int ClubB = 2;
    private const int ClubC = 3;
    private const int Iceland = 9;

    private const int FirstResultAthlete = 1;
    private const int SameYearSwitchAthlete = 2;
    private const int LaterYearSwitchAthlete = 3;
    private const int SameYearAfterGapAthlete = 4;
    private const int SameDayAthlete = 5;
    private const int EstimatedAfterResultAthlete = 6;
    private const int EstimatedFromModifiedAthlete = 7;
    private const int EstimatedWithoutResultsAthlete = 8;
    private const int StoredClubMatchesAthlete = 9;
    private const int IcelandAthlete = 10;
    private const int NoClubAthlete = 11;
    private const int OnlyIcelandAthlete = 12;

    private static readonly DateTime LongAgo = new(2010, 1, 1, 12, 0, 0, DateTimeKind.Unspecified);

    private readonly ClubHistoryMigrationDatabase _database = new(sqlServer);
    private List<string> _participationClubsBefore = [];

    public async ValueTask InitializeAsync()
    {
        await _database.CreateAtPreviousMigrationAsync();

        await _database.InsertClubAsync(ClubA, "club-a");
        await _database.InsertClubAsync(ClubB, "club-b");
        await _database.InsertClubAsync(ClubC, "club-c");
        await _database.InsertClubAsync(Iceland, "iceland");

        await _database.InsertAthleteAsync(FirstResultAthlete, ClubA, LongAgo, LongAgo);
        await _database.InsertResultAsync(101, FirstResultAthlete, ClubA, new DateOnly(2015, 5, 10));
        await _database.InsertResultAsync(102, FirstResultAthlete, ClubA, new DateOnly(2016, 5, 10));

        await _database.InsertAthleteAsync(SameYearSwitchAthlete, ClubB, LongAgo, LongAgo);
        await _database.InsertResultAsync(201, SameYearSwitchAthlete, ClubA, new DateOnly(2015, 3, 1));
        await _database.InsertResultAsync(202, SameYearSwitchAthlete, ClubB, new DateOnly(2015, 9, 1));

        await _database.InsertAthleteAsync(LaterYearSwitchAthlete, ClubB, LongAgo, LongAgo);
        await _database.InsertResultAsync(301, LaterYearSwitchAthlete, ClubA, new DateOnly(2014, 6, 1));
        await _database.InsertResultAsync(302, LaterYearSwitchAthlete, ClubA, new DateOnly(2015, 11, 1));
        await _database.InsertResultAsync(303, LaterYearSwitchAthlete, ClubB, new DateOnly(2016, 4, 1));

        await _database.InsertAthleteAsync(SameYearAfterGapAthlete, ClubB, LongAgo, LongAgo);
        await _database.InsertResultAsync(401, SameYearAfterGapAthlete, ClubA, new DateOnly(2014, 6, 1));
        await _database.InsertResultAsync(402, SameYearAfterGapAthlete, ClubA, new DateOnly(2016, 2, 1));
        await _database.InsertResultAsync(403, SameYearAfterGapAthlete, ClubB, new DateOnly(2016, 4, 1));

        await _database.InsertAthleteAsync(SameDayAthlete, ClubA, LongAgo, LongAgo);
        await _database.InsertResultAsync(502, SameDayAthlete, ClubB, new DateOnly(2015, 5, 10));
        await _database.InsertResultAsync(501, SameDayAthlete, ClubA, new DateOnly(2015, 5, 10));

        await _database.InsertAthleteAsync(EstimatedAfterResultAthlete, ClubC, new DateTime(2012, 1, 1, 9, 0, 0, DateTimeKind.Unspecified), new DateTime(2013, 1, 1, 9, 0, 0, DateTimeKind.Unspecified));
        await _database.InsertResultAsync(601, EstimatedAfterResultAthlete, ClubA, new DateOnly(2015, 5, 10));

        await _database.InsertAthleteAsync(EstimatedFromModifiedAthlete, ClubC, new DateTime(2012, 1, 1, 9, 0, 0, DateTimeKind.Unspecified), new DateTime(2020, 3, 3, 23, 30, 0, DateTimeKind.Unspecified));
        await _database.InsertResultAsync(701, EstimatedFromModifiedAthlete, ClubA, new DateOnly(2015, 5, 10));

        await _database.InsertAthleteAsync(EstimatedWithoutResultsAthlete, ClubC, new DateTime(2018, 2, 2, 9, 0, 0, DateTimeKind.Unspecified), new DateTime(2017, 1, 1, 9, 0, 0, DateTimeKind.Unspecified));

        await _database.InsertAthleteAsync(StoredClubMatchesAthlete, ClubA, new DateTime(2020, 1, 1, 9, 0, 0, DateTimeKind.Unspecified), new DateTime(2021, 1, 1, 9, 0, 0, DateTimeKind.Unspecified));
        await _database.InsertResultAsync(901, StoredClubMatchesAthlete, ClubA, new DateOnly(2015, 5, 10));

        await _database.InsertAthleteAsync(IcelandAthlete, Iceland, new DateTime(2020, 1, 1, 9, 0, 0, DateTimeKind.Unspecified), new DateTime(2021, 1, 1, 9, 0, 0, DateTimeKind.Unspecified));
        await _database.InsertResultAsync(1001, IcelandAthlete, Iceland, new DateOnly(2014, 1, 5));
        await _database.InsertResultAsync(1002, IcelandAthlete, ClubA, new DateOnly(2015, 5, 10));
        await _database.InsertResultAsync(1003, IcelandAthlete, Iceland, new DateOnly(2016, 1, 1));
        await _database.InsertResultAsync(1004, IcelandAthlete, null, new DateOnly(2017, 1, 1));

        await _database.InsertAthleteAsync(NoClubAthlete, null, LongAgo, LongAgo);
        await _database.InsertResultAsync(1101, NoClubAthlete, null, new DateOnly(2015, 5, 10));

        await _database.InsertAthleteAsync(OnlyIcelandAthlete, Iceland, LongAgo, LongAgo);
        await _database.InsertResultAsync(1201, OnlyIcelandAthlete, Iceland, new DateOnly(2015, 5, 10));

        _participationClubsBefore = await _database.GetParticipationClubsAsync();

        await _database.MigrateToAddClubHistoryAsync();
    }

    public async ValueTask DisposeAsync() => await _database.DisposeAsync();

    [Fact]
    public async Task StartsEntryOnMeetDate_ForFirstResultWithClub()
    {
        // Act
        List<ClubHistoryMigrationEntry> history = await _database.GetHistoryAsync(FirstResultAthlete);

        // Assert
        history.ShouldBe([new(ClubA, new DateOnly(2015, 5, 10), false, false)]);
    }

    [Fact]
    public async Task StartsSwitchOnMeetDate_WhenPreviousResultIsFromSameYear()
    {
        // Act
        List<ClubHistoryMigrationEntry> history = await _database.GetHistoryAsync(SameYearSwitchAthlete);

        // Assert
        history.ShouldBe(
        [
            new(ClubA, new DateOnly(2015, 3, 1), false, false),
            new(ClubB, new DateOnly(2015, 9, 1), false, false),
        ]);
    }

    [Fact]
    public async Task StartsSwitchOnFirstOfJanuary_WhenPreviousResultIsFromEarlierYear()
    {
        // Act
        List<ClubHistoryMigrationEntry> history = await _database.GetHistoryAsync(LaterYearSwitchAthlete);

        // Assert
        history.ShouldBe(
        [
            new(ClubA, new DateOnly(2014, 6, 1), false, false),
            new(ClubB, new DateOnly(2016, 1, 1), false, false),
        ]);
    }

    [Fact]
    public async Task StartsSwitchOnMeetDate_WhenPreviousResultWithSameClubIsFromSameYear()
    {
        // Act
        List<ClubHistoryMigrationEntry> history = await _database.GetHistoryAsync(SameYearAfterGapAthlete);

        // Assert
        history.ShouldBe(
        [
            new(ClubA, new DateOnly(2014, 6, 1), false, false),
            new(ClubB, new DateOnly(2016, 4, 1), false, false),
        ]);
    }

    [Fact]
    public async Task UsesClubOfHigherParticipationId_WhenResultsOnSameDateHaveDifferentClubs()
    {
        // Act
        List<ClubHistoryMigrationEntry> history = await _database.GetHistoryAsync(SameDayAthlete);

        // Assert
        history.ShouldBe(
        [
            new(ClubB, new DateOnly(2015, 5, 10), false, false),
            new(ClubA, new DateOnly(2015, 5, 11), true, false),
        ]);
    }

    [Fact]
    public async Task AddsEstimatedEntryTheDayAfterLastResult_WhenStoredClubDiffersAndDatesAreEarlier()
    {
        // Act
        List<ClubHistoryMigrationEntry> history = await _database.GetHistoryAsync(EstimatedAfterResultAthlete);

        // Assert
        history.ShouldBe(
        [
            new(ClubA, new DateOnly(2015, 5, 10), false, false),
            new(ClubC, new DateOnly(2015, 5, 11), true, false),
        ]);
    }

    [Fact]
    public async Task AddsEstimatedEntryOnLaterOfCreatedAndModifiedDates_WhenAfterLastResult()
    {
        // Act
        List<ClubHistoryMigrationEntry> history = await _database.GetHistoryAsync(EstimatedFromModifiedAthlete);

        // Assert
        history.ShouldBe(
        [
            new(ClubA, new DateOnly(2015, 5, 10), false, false),
            new(ClubC, new DateOnly(2020, 3, 3), true, false),
        ]);
    }

    [Fact]
    public async Task AddsEstimatedEntryForStoredClub_WhenAthleteHasNoResultWithClub()
    {
        // Act
        List<ClubHistoryMigrationEntry> history = await _database.GetHistoryAsync(EstimatedWithoutResultsAthlete);

        // Assert
        history.ShouldBe([new(ClubC, new DateOnly(2018, 2, 2), true, false)]);
    }

    [Fact]
    public async Task AddsNoEstimatedEntry_WhenStoredClubIsClubOfLastEntry()
    {
        // Act
        List<ClubHistoryMigrationEntry> history = await _database.GetHistoryAsync(StoredClubMatchesAthlete);

        // Assert
        history.ShouldBe([new(ClubA, new DateOnly(2015, 5, 10), false, false)]);
    }

    [Fact]
    public async Task LeavesIcelandClubOutOfHistory_AndTakesCurrentClubFromResults()
    {
        // Act
        List<ClubHistoryMigrationEntry> history = await _database.GetHistoryAsync(IcelandAthlete);

        // Assert
        history.ShouldBe([new(ClubA, new DateOnly(2015, 5, 10), false, false)]);
    }

    [Fact]
    public async Task AddsNoHistory_WhenAthleteHasOnlyIcelandClub()
    {
        // Act
        List<ClubHistoryMigrationEntry> history = await _database.GetHistoryAsync(OnlyIcelandAthlete);

        // Assert
        history.ShouldBeEmpty();
    }

    [Fact]
    public async Task AddsNoHistory_WhenAthleteHasNeitherStoredClubNorResultWithClub()
    {
        // Act
        List<ClubHistoryMigrationEntry> history = await _database.GetHistoryAsync(NoClubAthlete);

        // Assert
        history.ShouldBeEmpty();
    }

    [Fact]
    public async Task ChangesNoParticipation()
    {
        // Act
        List<string> participationClubs = await _database.GetParticipationClubsAsync();

        // Assert
        participationClubs.ShouldBe(_participationClubsBefore, ignoreOrder: true);
    }

    [Fact]
    public async Task DropsStoredClubColumn()
    {
        // Act
        int columns = await _database.CountAthleteColumnsNamedAsync("TeamId");

        // Assert
        columns.ShouldBe(0);
    }
}
