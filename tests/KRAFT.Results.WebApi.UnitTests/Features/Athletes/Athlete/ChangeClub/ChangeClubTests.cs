using KRAFT.Results.WebApi.Features.Athletes.ClubHistory;
using KRAFT.Results.WebApi.Features.Clubs;
using KRAFT.Results.WebApi.UnitTests.Builders;
using KRAFT.Results.WebApi.ValueObjects;

using Shouldly;

namespace KRAFT.Results.WebApi.UnitTests.Features.Athletes.Athlete.ChangeClub;

public sealed class ChangeClubTests
{
    private static readonly DateOnly FirstOfJanuary = new(DateTime.UtcNow.Year, 1, 1);
    private static readonly DateOnly Today = FirstOfJanuary.AddMonths(3);
    private static readonly DateOnly Later = FirstOfJanuary.AddMonths(6);

    private readonly Club _clubA = new ClubBuilder().WithId(1).Build();
    private readonly Club _clubB = new ClubBuilder().WithId(2).Build();
    private readonly Club _clubC = new ClubBuilder().WithId(3).Build();

    [Fact]
    public void AddsEntryStartingToday_WhenClubDiffersFromCurrent()
    {
        // Arrange
        WebApi.Features.Athletes.Athlete athlete = CreateAthlete(_clubA);

        // Act
        athlete.ChangeClub(_clubB, Today);

        // Assert
        History(athlete).ShouldBe([(1, FirstOfJanuary), (2, Today)]);
        ClubHistoryEntry added = athlete.ClubHistory.Single(e => e.StartDate == Today);
        added.IsEstimated.ShouldBeFalse();
        added.HasBoardExemption.ShouldBeFalse();
    }

    [Fact]
    public void MakesNewClubCurrentFromToday()
    {
        // Arrange
        WebApi.Features.Athletes.Athlete athlete = CreateAthlete(_clubA);

        // Act
        athlete.ChangeClub(_clubB, Today);

        // Assert
        athlete.ClubIdOn(Today.AddDays(-1)).ShouldBe(1);
        athlete.ClubIdOn(Today).ShouldBe(2);
    }

    [Fact]
    public void ChangesNothing_WhenClubIsCurrentClub()
    {
        // Arrange
        WebApi.Features.Athletes.Athlete athlete = CreateAthlete(_clubA);

        // Act
        athlete.ChangeClub(_clubA, Today);

        // Assert
        History(athlete).ShouldBe([(1, FirstOfJanuary)]);
    }

    [Fact]
    public void ReplacesClubOfEntryStartingToday()
    {
        // Arrange
        WebApi.Features.Athletes.Athlete athlete = CreateAthlete(_clubA);
        athlete.ChangeClub(_clubB, Today);

        // Act
        athlete.ChangeClub(_clubC, Today);

        // Assert
        History(athlete).ShouldBe([(1, FirstOfJanuary), (3, Today)]);
    }

    [Fact]
    public void RemovesEntryStartingToday_WhenPreviousEntryHasTheNewClub()
    {
        // Arrange
        WebApi.Features.Athletes.Athlete athlete = CreateAthlete(_clubA);
        athlete.ChangeClub(_clubB, Today);

        // Act
        athlete.ChangeClub(_clubA, Today);

        // Assert
        History(athlete).ShouldBe([(1, FirstOfJanuary)]);
    }

    [Fact]
    public void RemovesFutureEntry_WhenItHasTheNewClub()
    {
        // Arrange
        WebApi.Features.Athletes.Athlete athlete = CreateAthlete(_clubA);
        athlete.ChangeClub(_clubB, Later);

        // Act
        athlete.ChangeClub(_clubB, Today);

        // Assert
        History(athlete).ShouldBe([(1, FirstOfJanuary), (2, Today)]);
    }

    [Fact]
    public void RemovesFutureEntry_WhenEntryStartingTodayIsRemovedAndFutureEntryRepeatsPreviousClub()
    {
        // Arrange
        WebApi.Features.Athletes.Athlete athlete = CreateAthlete(_clubA);
        athlete.ChangeClub(_clubB, Later);
        athlete.ChangeClub(_clubC, Today);

        // Act
        athlete.ChangeClub(_clubA, Today);

        // Assert
        History(athlete).ShouldBe([(1, FirstOfJanuary), (2, Later)]);
    }

    [Fact]
    public void KeepsFutureEntry_WhenItHasAnotherClub()
    {
        // Arrange
        WebApi.Features.Athletes.Athlete athlete = CreateAthlete(_clubA);
        athlete.ChangeClub(_clubC, Later);

        // Act
        athlete.ChangeClub(_clubB, Today);

        // Assert
        History(athlete).ShouldBe([(1, FirstOfJanuary), (2, Today), (3, Later)]);
    }

    [Fact]
    public void ReturnsNoClub_BeforeFirstEntry()
    {
        // Arrange
        WebApi.Features.Athletes.Athlete athlete = CreateAthlete(_clubA);

        // Act
        int? clubId = athlete.ClubIdOn(FirstOfJanuary.AddDays(-1));

        // Assert
        clubId.ShouldBeNull();
    }

    private static WebApi.Features.Athletes.Athlete CreateAthlete(Club club) =>
        WebApi.Features.Athletes.Athlete.Create(new UserBuilder().Build(), "John", "Doe", "m", Country.Iceland, null, club).FromResult();

    private static List<(int ClubId, DateOnly StartDate)> History(WebApi.Features.Athletes.Athlete athlete) =>
        athlete.ClubHistory
            .OrderBy(e => e.StartDate)
            .Select(e => (e.ClubId, e.StartDate))
            .ToList();
}
