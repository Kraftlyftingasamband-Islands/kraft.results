using KRAFT.Results.Contracts;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Athletes.ClubHistory;
using KRAFT.Results.WebApi.Features.Clubs;
using KRAFT.Results.WebApi.UnitTests.Builders;

using Shouldly;

using static KRAFT.Results.WebApi.UnitTests.Features.Athletes.Athlete.ClubHistory.ClubHistoryTestAthlete;

namespace KRAFT.Results.WebApi.UnitTests.Features.Athletes.Athlete.ClubHistory;

public sealed class AddClubHistoryEntryTests
{
    private static readonly DateOnly Joined = new(2023, 1, 1);
    private static readonly DateOnly March2024 = new(2024, 3, 1);
    private static readonly DateOnly October2024 = new(2024, 10, 1);

    private readonly Club _clubA = new ClubBuilder().WithId(1).Build();
    private readonly Club _clubB = new ClubBuilder().WithId(2).Build();
    private readonly Club _clubC = new ClubBuilder().WithId(3).Build();

    [Fact]
    public void AddsEntryWithoutMarks_WhenFirstSwitchOfTheYear()
    {
        // Arrange
        WebApi.Features.Athletes.Athlete athlete = CreateAthlete(_clubA, Joined);

        // Act
        Result<ClubHistoryEntry> result = athlete.AddClubHistoryEntry(new UserBuilder().Build(), _clubB, March2024, hasBoardExemption: false);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        History(athlete).ShouldBe([(1, Joined), (2, March2024)]);
        ClubHistoryEntry added = result.FromResult();
        added.IsEstimated.ShouldBeFalse();
        added.HasBoardExemption.ShouldBeFalse();
    }

    [Fact]
    public void AllowsFutureStartDate()
    {
        // Arrange
        WebApi.Features.Athletes.Athlete athlete = CreateAthlete(_clubA, Joined);
        DateOnly future = DateOnly.FromDateTime(DateTime.UtcNow).AddYears(2);

        // Act
        Result<ClubHistoryEntry> result = athlete.AddClubHistoryEntry(new UserBuilder().Build(), _clubB, future, hasBoardExemption: false);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        History(athlete).ShouldBe([(1, Joined), (2, future)]);
    }

    [Fact]
    public void ReturnsOneSwitchPerYear_WhenSecondSwitchInYearHasNoExemption()
    {
        // Arrange
        WebApi.Features.Athletes.Athlete athlete = CreateAthlete(_clubA, Joined);
        Add(athlete, _clubB, March2024);

        // Act
        Result<ClubHistoryEntry> result = athlete.AddClubHistoryEntry(new UserBuilder().Build(), _clubC, October2024, hasBoardExemption: false);

        // Assert
        result.Error.Code.ShouldBe(ErrorCodes.ClubHistoryOneSwitchPerYear);
        History(athlete).ShouldBe([(1, Joined), (2, March2024)]);
    }

    [Fact]
    public void AddsEntryMarkedWithExemption_WhenSecondSwitchInYearHasExemption()
    {
        // Arrange
        WebApi.Features.Athletes.Athlete athlete = CreateAthlete(_clubA, Joined);
        Add(athlete, _clubB, March2024);

        // Act
        Result<ClubHistoryEntry> result = athlete.AddClubHistoryEntry(new UserBuilder().Build(), _clubC, October2024, hasBoardExemption: true);

        // Assert
        result.FromResult().HasBoardExemption.ShouldBeTrue();
        History(athlete).ShouldBe([(1, Joined), (2, March2024), (3, October2024)]);
    }

    [Fact]
    public void StoresNoExemption_WhenExemptionWasNotNeeded()
    {
        // Arrange
        WebApi.Features.Athletes.Athlete athlete = CreateAthlete(_clubA, Joined);

        // Act
        Result<ClubHistoryEntry> result = athlete.AddClubHistoryEntry(new UserBuilder().Build(), _clubB, March2024, hasBoardExemption: true);

        // Assert
        result.FromResult().HasBoardExemption.ShouldBeFalse();
    }

    [Fact]
    public void CountsJoiningAsNoSwitch_WhenOldestEntryIsInTheSameYear()
    {
        // Arrange
        WebApi.Features.Athletes.Athlete athlete = CreateAthlete(_clubA, new DateOnly(2024, 1, 1));

        // Act
        Result<ClubHistoryEntry> result = athlete.AddClubHistoryEntry(new UserBuilder().Build(), _clubB, March2024, hasBoardExemption: false);

        // Assert
        result.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void NeverRefusesNewOldestEntry_WhenItBecomesTheJoining()
    {
        // Arrange
        WebApi.Features.Athletes.Athlete athlete = CreateAthlete(_clubA, March2024);
        Add(athlete, _clubB, October2024);

        // Act
        Result<ClubHistoryEntry> result = athlete.AddClubHistoryEntry(new UserBuilder().Build(), _clubC, new DateOnly(2024, 1, 15), hasBoardExemption: false);

        // Assert
        result.FromResult().HasBoardExemption.ShouldBeFalse();
        History(athlete).ShouldBe([(3, new DateOnly(2024, 1, 15)), (1, March2024), (2, October2024)]);
    }

    [Fact]
    public void CountsExistingExemptedSwitches_WhenCountingTheYear()
    {
        // Arrange
        WebApi.Features.Athletes.Athlete athlete = CreateAthlete(_clubA, Joined);
        Add(athlete, _clubB, March2024);
        Add(athlete, _clubC, new DateOnly(2024, 6, 1), hasBoardExemption: true);

        // Act
        Result<ClubHistoryEntry> result = athlete.AddClubHistoryEntry(new UserBuilder().Build(), _clubA, October2024, hasBoardExemption: false);

        // Assert
        result.Error.Code.ShouldBe(ErrorCodes.ClubHistoryOneSwitchPerYear);
    }

    [Fact]
    public void ReturnsDuplicateStartDate_WhenAnEntryStartsThatDay()
    {
        // Arrange
        WebApi.Features.Athletes.Athlete athlete = CreateAthlete(_clubA, Joined);

        // Act
        Result<ClubHistoryEntry> result = athlete.AddClubHistoryEntry(new UserBuilder().Build(), _clubB, Joined, hasBoardExemption: false);

        // Assert
        result.Error.Code.ShouldBe(ErrorCodes.ClubHistoryDuplicateStartDate);
    }

    [Fact]
    public void ReturnsSameClubInARow_WhenPreviousEntryHasTheClub()
    {
        // Arrange
        WebApi.Features.Athletes.Athlete athlete = CreateAthlete(_clubA, Joined);

        // Act
        Result<ClubHistoryEntry> result = athlete.AddClubHistoryEntry(new UserBuilder().Build(), _clubA, March2024, hasBoardExemption: false);

        // Assert
        result.Error.Code.ShouldBe(ErrorCodes.ClubHistorySameClubInARow);
        History(athlete).ShouldBe([(1, Joined)]);
    }

    [Fact]
    public void ReturnsSameClubInARow_WhenNextEntryHasTheClub()
    {
        // Arrange
        WebApi.Features.Athletes.Athlete athlete = CreateAthlete(_clubA, Joined);
        Add(athlete, _clubB, October2024);

        // Act
        Result<ClubHistoryEntry> result = athlete.AddClubHistoryEntry(new UserBuilder().Build(), _clubB, March2024, hasBoardExemption: false);

        // Assert
        result.Error.Code.ShouldBe(ErrorCodes.ClubHistorySameClubInARow);
    }

    [Fact]
    public void AddsEntryBetweenTwoOthers_WhenClubDiffersFromBoth()
    {
        // Arrange
        WebApi.Features.Athletes.Athlete athlete = CreateAthlete(_clubA, Joined);
        Add(athlete, _clubC, October2024);

        // Act
        Result<ClubHistoryEntry> result = athlete.AddClubHistoryEntry(new UserBuilder().Build(), _clubB, new DateOnly(2023, 6, 1), hasBoardExemption: false);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        History(athlete).ShouldBe([(1, Joined), (2, new DateOnly(2023, 6, 1)), (3, October2024)]);
    }
}
