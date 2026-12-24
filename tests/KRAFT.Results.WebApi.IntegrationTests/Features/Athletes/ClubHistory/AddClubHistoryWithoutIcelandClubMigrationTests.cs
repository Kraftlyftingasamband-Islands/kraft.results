using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Athletes.ClubHistory;

public sealed class AddClubHistoryWithoutIcelandClubMigrationTests(SqlServerFixture sqlServer) : IAsyncLifetime
{
    private const int ClubA = 1;
    private const int ClubB = 2;

    private const int ResultsAthlete = 1;
    private const int StoredClubAthlete = 2;

    private static readonly DateTime LongAgo = new(2010, 1, 1, 12, 0, 0, DateTimeKind.Unspecified);

    private readonly ClubHistoryMigrationDatabase _database = new(sqlServer);

    public async ValueTask InitializeAsync()
    {
        await _database.CreateAtPreviousMigrationAsync();

        await _database.InsertClubAsync(ClubA, "club-a");
        await _database.InsertClubAsync(ClubB, "club-b");

        await _database.InsertAthleteAsync(ResultsAthlete, ClubA, LongAgo, LongAgo);
        await _database.InsertResultAsync(101, ResultsAthlete, ClubA, new DateOnly(2015, 5, 10));
        await _database.InsertResultAsync(102, ResultsAthlete, ClubB, new DateOnly(2016, 5, 10));

        await _database.InsertAthleteAsync(StoredClubAthlete, ClubB, new DateTime(2018, 2, 2, 9, 0, 0, DateTimeKind.Unspecified), LongAgo);

        await _database.MigrateToAddClubHistoryAsync();
    }

    public async ValueTask DisposeAsync() => await _database.DisposeAsync();

    [Fact]
    public async Task BuildsHistoryFromResultsAndStoredClub()
    {
        // Act
        List<ClubHistoryMigrationEntry> history = await _database.GetHistoryAsync(ResultsAthlete);

        // Assert
        history.ShouldBe(
        [
            new(ClubA, new DateOnly(2015, 5, 10), false, false),
            new(ClubB, new DateOnly(2016, 1, 1), false, false),
            new(ClubA, new DateOnly(2016, 5, 11), true, false),
        ]);
    }

    [Fact]
    public async Task AddsEstimatedEntryForStoredClub_WhenNoIcelandClubExists()
    {
        // Act
        List<ClubHistoryMigrationEntry> history = await _database.GetHistoryAsync(StoredClubAthlete);

        // Assert
        history.ShouldBe([new(ClubB, new DateOnly(2018, 2, 2), true, false)]);
    }
}
