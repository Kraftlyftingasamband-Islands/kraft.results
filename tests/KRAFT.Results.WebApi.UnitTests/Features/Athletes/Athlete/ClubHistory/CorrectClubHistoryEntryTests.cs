using KRAFT.Results.Contracts;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Athletes.ClubHistory;
using KRAFT.Results.WebApi.Features.Clubs;
using KRAFT.Results.WebApi.UnitTests.Builders;
using KRAFT.Results.WebApi.UnitTests.Helpers;

using Shouldly;

using static KRAFT.Results.WebApi.UnitTests.Features.Athletes.Athlete.ClubHistory.ClubHistoryTestAthlete;

namespace KRAFT.Results.WebApi.UnitTests.Features.Athletes.Athlete.ClubHistory;

public sealed class CorrectClubHistoryEntryTests
{
    private static readonly DateOnly Joined = new(2023, 1, 1);
    private static readonly DateOnly March2024 = new(2024, 3, 1);
    private static readonly DateOnly October2024 = new(2024, 10, 1);

    private readonly Club _clubA = new ClubBuilder().WithId(1).Build();
    private readonly Club _clubB = new ClubBuilder().WithId(2).Build();
    private readonly Club _clubC = new ClubBuilder().WithId(3).Build();

    [Fact]
    public void SetsClubAndStartDate()
    {
        // Arrange
        WebApi.Features.Athletes.Athlete athlete = CreateAthlete(_clubA, Joined);
        ClubHistoryEntry entry = Add(athlete, _clubB, March2024);

        // Act
        Result result = athlete.CorrectClubHistoryEntry(new UserBuilder().Build(), entry.ClubHistoryEntryId, _clubC, October2024, byClub: false);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        History(athlete).ShouldBe([(1, Joined), (3, October2024)]);
    }

    [Fact]
    public void ClearsEstimatedMark()
    {
        // Arrange
        WebApi.Features.Athletes.Athlete athlete = CreateAthlete(_clubA, Joined);
        ClubHistoryEntry entry = athlete.ClubHistory.Single();
        ParticipationTestHelper.SetProperty(entry, nameof(ClubHistoryEntry.IsEstimated), true);

        // Act
        athlete.CorrectClubHistoryEntry(new UserBuilder().Build(), entry.ClubHistoryEntryId, _clubA, Joined.AddDays(10), byClub: false);

        // Assert
        entry.IsEstimated.ShouldBeFalse();
    }

    [Fact]
    public void KeepsBoardExemption()
    {
        // Arrange
        WebApi.Features.Athletes.Athlete athlete = CreateAthlete(_clubA, Joined);
        Add(athlete, _clubB, March2024);
        ClubHistoryEntry exempted = Add(athlete, _clubC, October2024, hasBoardExemption: true);

        // Act
        athlete.CorrectClubHistoryEntry(new UserBuilder().Build(), exempted.ClubHistoryEntryId, _clubC, October2024.AddDays(1), byClub: false);

        // Assert
        exempted.HasBoardExemption.ShouldBeTrue();
    }

    [Fact]
    public void IsNotRefusedByTheYearlyRule_WhenMovedIntoAYearWithASwitch()
    {
        // Arrange
        WebApi.Features.Athletes.Athlete athlete = CreateAthlete(_clubA, Joined);
        Add(athlete, _clubB, March2024);
        ClubHistoryEntry later = Add(athlete, _clubC, new DateOnly(2025, 5, 1));

        // Act
        Result result = athlete.CorrectClubHistoryEntry(new UserBuilder().Build(), later.ClubHistoryEntryId, _clubC, October2024, byClub: false);

        // Assert
        result.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void ReturnsEntryNotFound_WhenEntryIsNotTheAthletes()
    {
        // Arrange
        WebApi.Features.Athletes.Athlete athlete = CreateAthlete(_clubA, Joined);

        // Act
        Result result = athlete.CorrectClubHistoryEntry(new UserBuilder().Build(), 999, _clubB, March2024, byClub: false);

        // Assert
        result.Error.Code.ShouldBe(ClubHistoryErrors.EntryNotFoundCode);
    }

    [Fact]
    public void ReturnsDuplicateStartDate_WhenAnotherEntryStartsThatDay()
    {
        // Arrange
        WebApi.Features.Athletes.Athlete athlete = CreateAthlete(_clubA, Joined);
        ClubHistoryEntry entry = Add(athlete, _clubB, March2024);

        // Act
        Result result = athlete.CorrectClubHistoryEntry(new UserBuilder().Build(), entry.ClubHistoryEntryId, _clubB, Joined, byClub: false);

        // Assert
        result.Error.Code.ShouldBe(ErrorCodes.ClubHistoryDuplicateStartDate);
        History(athlete).ShouldBe([(1, Joined), (2, March2024)]);
    }

    [Fact]
    public void ReturnsSameClubInARow_WhenNeighbourHasTheClub()
    {
        // Arrange
        WebApi.Features.Athletes.Athlete athlete = CreateAthlete(_clubA, Joined);
        ClubHistoryEntry entry = Add(athlete, _clubB, March2024);

        // Act
        Result result = athlete.CorrectClubHistoryEntry(new UserBuilder().Build(), entry.ClubHistoryEntryId, _clubA, March2024, byClub: false);

        // Assert
        result.Error.Code.ShouldBe(ErrorCodes.ClubHistorySameClubInARow);
        History(athlete).ShouldBe([(1, Joined), (2, March2024)]);
    }

    [Fact]
    public void ReturnsSameClubInARow_WhenMovingLeavesFormerNeighboursWithTheSameClub()
    {
        // Arrange
        WebApi.Features.Athletes.Athlete athlete = CreateAthlete(_clubA, Joined);
        ClubHistoryEntry middle = Add(athlete, _clubB, March2024);
        Add(athlete, _clubA, new DateOnly(2025, 3, 1));

        // Act
        Result result = athlete.CorrectClubHistoryEntry(new UserBuilder().Build(), middle.ClubHistoryEntryId, _clubB, new DateOnly(2026, 3, 1), byClub: false);

        // Assert
        result.Error.Code.ShouldBe(ErrorCodes.ClubHistorySameClubInARow);
    }
}
