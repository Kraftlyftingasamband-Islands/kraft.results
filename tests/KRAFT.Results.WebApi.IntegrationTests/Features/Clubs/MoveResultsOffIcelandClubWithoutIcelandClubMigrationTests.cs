using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Clubs;

public sealed class MoveResultsOffIcelandClubWithoutIcelandClubMigrationTests(SqlServerFixture sqlServer) : IAsyncLifetime
{
    private const int ClubA = 1;
    private const int Athlete = 1;

    private readonly IcelandClubMigrationDatabase _database = new(sqlServer);

    public async ValueTask InitializeAsync()
    {
        await _database.CreateAtPreviousMigrationAsync();

        await _database.InsertClubAsync(ClubA, "club-a");
        await _database.InsertAthleteAsync(Athlete);
        await _database.InsertHistoryEntryAsync(Athlete, ClubA, new DateOnly(2015, 1, 1));
        await _database.InsertResultAsync(101, Athlete, null, new DateOnly(2016, 5, 1), isInternational: true);

        await _database.MigrateToLatestAsync();
    }

    public async ValueTask DisposeAsync() => await _database.DisposeAsync();

    [Fact]
    public async Task SetsClubOnInternationalParticipationWithoutClub_WhenNoIcelandClubExists()
    {
        // Act
        int? club = await _database.GetParticipationClubAsync(101);

        // Assert
        club.ShouldBe(ClubA);
    }
}
