using KRAFT.Results.WebApi.IntegrationTests.Features.Athletes.ClubHistory;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Clubs;

public sealed class MoveResultsOffIcelandClubMigrationTests(SqlServerFixture sqlServer) : IAsyncLifetime
{
    private const int ClubA = 1;
    private const int ClubB = 2;
    private const int Norway = 8;
    private const int Iceland = 9;

    private const int SwitchAthlete = 1;
    private const int InternationalWithoutClubAthlete = 2;
    private const int SameYearBeforeFirstEntryAthlete = 3;
    private const int EarlierYearBeforeFirstEntryAthlete = 4;
    private const int Before2009Athlete = 5;
    private const int NoHistoryAthlete = 6;
    private const int DomesticWithoutClubAthlete = 7;
    private const int OtherClubsAthlete = 8;
    private const int IcelandBetweenSameClubAthlete = 9;
    private const int OnlyIcelandEntryAthlete = 10;
    private const int IcelandBetweenDifferentClubsAthlete = 11;

    private readonly IcelandClubMigrationDatabase _database = new(sqlServer);
    private string _countsBefore = string.Empty;

    public async ValueTask InitializeAsync()
    {
        await _database.CreateAtPreviousMigrationAsync();

        await _database.InsertClubAsync(ClubA, "club-a");
        await _database.InsertClubAsync(ClubB, "club-b");
        await _database.InsertClubAsync(Norway, "norway");
        await _database.InsertClubAsync(Iceland, "iceland");

        await _database.InsertAthleteAsync(SwitchAthlete);
        await _database.InsertHistoryEntryAsync(SwitchAthlete, ClubA, new DateOnly(2015, 1, 1));
        await _database.InsertHistoryEntryAsync(SwitchAthlete, ClubB, new DateOnly(2017, 3, 1));
        await _database.InsertResultAsync(101, SwitchAthlete, Iceland, new DateOnly(2017, 2, 28), isInternational: true);
        await _database.InsertResultAsync(102, SwitchAthlete, Iceland, new DateOnly(2017, 3, 1), isInternational: true);

        await _database.InsertAthleteAsync(InternationalWithoutClubAthlete);
        await _database.InsertHistoryEntryAsync(InternationalWithoutClubAthlete, ClubA, new DateOnly(2015, 5, 10));
        await _database.InsertResultAsync(201, InternationalWithoutClubAthlete, null, new DateOnly(2015, 8, 1), isInternational: true);

        await _database.InsertAthleteAsync(SameYearBeforeFirstEntryAthlete);
        await _database.InsertHistoryEntryAsync(SameYearBeforeFirstEntryAthlete, ClubA, new DateOnly(2018, 6, 1));
        await _database.InsertResultAsync(301, SameYearBeforeFirstEntryAthlete, Iceland, new DateOnly(2018, 2, 1), isInternational: true);
        await _database.InsertResultAsync(302, SameYearBeforeFirstEntryAthlete, null, new DateOnly(2018, 3, 1), isInternational: true);

        await _database.InsertAthleteAsync(EarlierYearBeforeFirstEntryAthlete);
        await _database.InsertHistoryEntryAsync(EarlierYearBeforeFirstEntryAthlete, ClubA, new DateOnly(2018, 1, 1));
        await _database.InsertResultAsync(401, EarlierYearBeforeFirstEntryAthlete, Iceland, new DateOnly(2017, 12, 31), isInternational: true);
        await _database.InsertResultAsync(402, EarlierYearBeforeFirstEntryAthlete, null, new DateOnly(2017, 11, 1), isInternational: true);

        await _database.InsertAthleteAsync(Before2009Athlete);
        await _database.InsertHistoryEntryAsync(Before2009Athlete, ClubA, new DateOnly(2012, 5, 1));
        await _database.InsertResultAsync(501, Before2009Athlete, null, new DateOnly(2008, 5, 1), isInternational: true);

        await _database.InsertAthleteAsync(NoHistoryAthlete);
        await _database.InsertResultAsync(601, NoHistoryAthlete, Iceland, new DateOnly(2016, 5, 1), isInternational: true);

        await _database.InsertAthleteAsync(DomesticWithoutClubAthlete);
        await _database.InsertHistoryEntryAsync(DomesticWithoutClubAthlete, ClubA, new DateOnly(2015, 1, 1));
        await _database.InsertResultAsync(701, DomesticWithoutClubAthlete, null, new DateOnly(2016, 5, 1), isInternational: false);

        await _database.InsertAthleteAsync(OtherClubsAthlete);
        await _database.InsertHistoryEntryAsync(OtherClubsAthlete, ClubA, new DateOnly(2015, 1, 1));
        await _database.InsertResultAsync(801, OtherClubsAthlete, ClubB, new DateOnly(2016, 5, 1), isInternational: true);
        await _database.InsertResultAsync(802, OtherClubsAthlete, Norway, new DateOnly(2016, 6, 1), isInternational: true);
        await _database.InsertResultAsync(803, OtherClubsAthlete, ClubB, new DateOnly(2016, 7, 1), isInternational: false);

        await _database.InsertAthleteAsync(IcelandBetweenSameClubAthlete);
        await _database.InsertHistoryEntryAsync(IcelandBetweenSameClubAthlete, ClubA, new DateOnly(2014, 1, 1), isEstimated: true);
        await _database.InsertHistoryEntryAsync(IcelandBetweenSameClubAthlete, Iceland, new DateOnly(2015, 1, 1));
        await _database.InsertHistoryEntryAsync(IcelandBetweenSameClubAthlete, ClubA, new DateOnly(2016, 1, 1), hasBoardExemption: true);
        await _database.InsertResultAsync(901, IcelandBetweenSameClubAthlete, Iceland, new DateOnly(2015, 6, 1), isInternational: true);

        await _database.InsertAthleteAsync(OnlyIcelandEntryAthlete);
        await _database.InsertHistoryEntryAsync(OnlyIcelandEntryAthlete, Iceland, new DateOnly(2015, 1, 1));
        await _database.InsertResultAsync(1001, OnlyIcelandEntryAthlete, Iceland, new DateOnly(2015, 6, 1), isInternational: true);

        await _database.InsertAthleteAsync(IcelandBetweenDifferentClubsAthlete);
        await _database.InsertHistoryEntryAsync(IcelandBetweenDifferentClubsAthlete, ClubA, new DateOnly(2014, 1, 1));
        await _database.InsertHistoryEntryAsync(IcelandBetweenDifferentClubsAthlete, Iceland, new DateOnly(2015, 1, 1));
        await _database.InsertHistoryEntryAsync(IcelandBetweenDifferentClubsAthlete, ClubB, new DateOnly(2016, 1, 1));
        await _database.InsertResultAsync(1101, IcelandBetweenDifferentClubsAthlete, Iceland, new DateOnly(2015, 6, 1), isInternational: true);

        _countsBefore = await _database.GetParticipationAndAttemptCountsAsync();

        await _database.MigrateToLatestAsync();
    }

    public async ValueTask DisposeAsync() => await _database.DisposeAsync();

    [Fact]
    public async Task DeletesIcelandClub()
    {
        // Act
        int clubs = await _database.CountClubsWithSlugAsync("iceland");

        // Assert
        clubs.ShouldBe(0);
    }

    [Fact]
    public async Task LeavesNoParticipationOrHistoryEntryReferringToIcelandClub()
    {
        // Act
        int rows = await _database.CountRowsReferringToClubAsync(Iceland);

        // Assert
        rows.ShouldBe(0);
    }

    [Fact]
    public async Task SetsClubInForceOnMeetDate_ForIcelandParticipations()
    {
        // Act
        int? beforeSwitch = await _database.GetParticipationClubAsync(101);
        int? onSwitchDate = await _database.GetParticipationClubAsync(102);

        // Assert
        beforeSwitch.ShouldBe(ClubA);
        onSwitchDate.ShouldBe(ClubB);
    }

    [Fact]
    public async Task SetsClubInForceOnMeetDate_ForInternationalParticipationWithoutClub()
    {
        // Act
        int? club = await _database.GetParticipationClubAsync(201);

        // Assert
        club.ShouldBe(ClubA);
    }

    [Fact]
    public async Task SetsFirstClub_WhenMeetIsBeforeFirstEntryInSameYear()
    {
        // Act
        int? icelandParticipation = await _database.GetParticipationClubAsync(301);
        int? participationWithoutClub = await _database.GetParticipationClubAsync(302);

        // Assert
        icelandParticipation.ShouldBe(ClubA);
        participationWithoutClub.ShouldBe(ClubA);
    }

    [Fact]
    public async Task LeavesNoClub_WhenMeetIsBeforeFirstEntryInEarlierYear()
    {
        // Act
        int? icelandParticipation = await _database.GetParticipationClubAsync(401);
        int? participationWithoutClub = await _database.GetParticipationClubAsync(402);

        // Assert
        icelandParticipation.ShouldBeNull();
        participationWithoutClub.ShouldBeNull();
    }

    [Fact]
    public async Task LeavesNoClub_ForInternationalResultBefore2009()
    {
        // Act
        int? club = await _database.GetParticipationClubAsync(501);

        // Assert
        club.ShouldBeNull();
    }

    [Fact]
    public async Task LeavesNoClub_WhenAthleteHasNoHistory()
    {
        // Act
        int? club = await _database.GetParticipationClubAsync(601);

        // Assert
        club.ShouldBeNull();
    }

    [Fact]
    public async Task LeavesDomesticParticipationWithoutClubUnchanged()
    {
        // Act
        int? club = await _database.GetParticipationClubAsync(701);

        // Assert
        club.ShouldBeNull();
    }

    [Fact]
    public async Task KeepsClubOfParticipationsOfOtherClubs()
    {
        // Act
        int?[] clubs =
        [
            await _database.GetParticipationClubAsync(801),
            await _database.GetParticipationClubAsync(802),
            await _database.GetParticipationClubAsync(803),
        ];

        // Assert
        clubs.ShouldBe([ClubB, Norway, ClubB]);
    }

    [Fact]
    public async Task RemovesIcelandEntry_AndKeepsOlderOfSameClubNeighbours()
    {
        // Act
        List<ClubHistoryMigrationEntry> history = await _database.GetHistoryAsync(IcelandBetweenSameClubAthlete);
        int? club = await _database.GetParticipationClubAsync(901);

        // Assert
        history.ShouldBe([new(ClubA, new DateOnly(2014, 1, 1), true, false)]);
        club.ShouldBe(ClubA);
    }

    [Fact]
    public async Task LeavesEmptyHistoryAndNoClub_WhenOnlyEntryWasIceland()
    {
        // Act
        List<ClubHistoryMigrationEntry> history = await _database.GetHistoryAsync(OnlyIcelandEntryAthlete);
        int? club = await _database.GetParticipationClubAsync(1001);

        // Assert
        history.ShouldBeEmpty();
        club.ShouldBeNull();
    }

    [Fact]
    public async Task RemovesIcelandEntry_AndKeepsNeighboursWithDifferentClubs()
    {
        // Act
        List<ClubHistoryMigrationEntry> history = await _database.GetHistoryAsync(IcelandBetweenDifferentClubsAthlete);
        int? club = await _database.GetParticipationClubAsync(1101);

        // Assert
        history.ShouldBe(
        [
            new(ClubA, new DateOnly(2014, 1, 1), false, false),
            new(ClubB, new DateOnly(2016, 1, 1), false, false),
        ]);
        club.ShouldBe(ClubA);
    }

    [Fact]
    public async Task KeepsParticipationAndAttemptCounts()
    {
        // Act
        string counts = await _database.GetParticipationAndAttemptCountsAsync();

        // Assert
        counts.ShouldBe(_countsBefore);
    }
}
