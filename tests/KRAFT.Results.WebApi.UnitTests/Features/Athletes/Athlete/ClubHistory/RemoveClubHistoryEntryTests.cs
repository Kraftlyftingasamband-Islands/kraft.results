using KRAFT.Results.Contracts;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Athletes.ClubHistory;
using KRAFT.Results.WebApi.Features.Clubs;
using KRAFT.Results.WebApi.UnitTests.Builders;
using KRAFT.Results.WebApi.UnitTests.Helpers;

using Shouldly;

using static KRAFT.Results.WebApi.UnitTests.Features.Athletes.Athlete.ClubHistory.ClubHistoryTestAthlete;

namespace KRAFT.Results.WebApi.UnitTests.Features.Athletes.Athlete.ClubHistory;

public sealed class RemoveClubHistoryEntryTests
{
    private static readonly DateOnly Joined = new(2023, 1, 1);
    private static readonly DateOnly March2024 = new(2024, 3, 1);
    private static readonly DateOnly March2025 = new(2025, 3, 1);

    private readonly Club _clubA = new ClubBuilder().WithId(1).Build();
    private readonly Club _clubB = new ClubBuilder().WithId(2).Build();
    private readonly Club _clubC = new ClubBuilder().WithId(3).Build();

    [Fact]
    public void RemovesTheEntry()
    {
        // Arrange
        WebApi.Features.Athletes.Athlete athlete = CreateAthlete(_clubA, Joined);
        ClubHistoryEntry entry = Add(athlete, _clubB, March2024);

        // Act
        Result result = athlete.RemoveClubHistoryEntry(entry.ClubHistoryEntryId);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        History(athlete).ShouldBe([(1, Joined)]);
    }

    [Fact]
    public void JoinsNeighboursOfTheSameClubIntoTheOlderOne()
    {
        // Arrange
        WebApi.Features.Athletes.Athlete athlete = CreateAthlete(_clubA, Joined);
        ClubHistoryEntry older = athlete.ClubHistory.Single();
        ParticipationTestHelper.SetProperty(older, nameof(ClubHistoryEntry.IsEstimated), true);
        ClubHistoryEntry middle = Add(athlete, _clubB, March2024);
        Add(athlete, _clubA, March2025);

        // Act
        athlete.RemoveClubHistoryEntry(middle.ClubHistoryEntryId);

        // Assert
        History(athlete).ShouldBe([(1, Joined)]);
        older.IsEstimated.ShouldBeTrue();
    }

    [Fact]
    public void KeepsNeighbours_WhenTheirClubsDiffer()
    {
        // Arrange
        WebApi.Features.Athletes.Athlete athlete = CreateAthlete(_clubA, Joined);
        ClubHistoryEntry middle = Add(athlete, _clubB, March2024);
        Add(athlete, _clubC, March2025);

        // Act
        athlete.RemoveClubHistoryEntry(middle.ClubHistoryEntryId);

        // Assert
        History(athlete).ShouldBe([(1, Joined), (3, March2025)]);
    }

    [Fact]
    public void RemovesOldestEntry_LeavingTheNextAsTheJoining()
    {
        // Arrange
        WebApi.Features.Athletes.Athlete athlete = CreateAthlete(_clubA, Joined);
        ClubHistoryEntry oldest = athlete.ClubHistory.Single();
        Add(athlete, _clubB, March2024);

        // Act
        Result result = athlete.RemoveClubHistoryEntry(oldest.ClubHistoryEntryId);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        History(athlete).ShouldBe([(2, March2024)]);
    }

    [Fact]
    public void ReturnsOnlyEntry_WhenRemovingTheOnlyEntry()
    {
        // Arrange
        WebApi.Features.Athletes.Athlete athlete = CreateAthlete(_clubA, Joined);

        // Act
        Result result = athlete.RemoveClubHistoryEntry(athlete.ClubHistory.Single().ClubHistoryEntryId);

        // Assert
        result.Error.Code.ShouldBe(ErrorCodes.ClubHistoryOnlyEntry);
        History(athlete).ShouldBe([(1, Joined)]);
    }

    [Fact]
    public void ReturnsEntryNotFound_WhenEntryIsNotTheAthletes()
    {
        // Arrange
        WebApi.Features.Athletes.Athlete athlete = CreateAthlete(_clubA, Joined);

        // Act
        Result result = athlete.RemoveClubHistoryEntry(999);

        // Assert
        result.Error.Code.ShouldBe(ClubHistoryErrors.EntryNotFoundCode);
    }
}
