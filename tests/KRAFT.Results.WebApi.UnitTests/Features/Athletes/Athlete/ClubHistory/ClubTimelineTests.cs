using KRAFT.Results.WebApi.Features.Athletes.ClubHistory;
using KRAFT.Results.WebApi.Features.Clubs;
using KRAFT.Results.WebApi.UnitTests.Builders;

using Shouldly;

namespace KRAFT.Results.WebApi.UnitTests.Features.Athletes.Athlete.ClubHistory;

public sealed class ClubTimelineTests
{
    private static readonly DateOnly Joined = new(2020, 1, 1);
    private static readonly DateOnly Switched = new(2022, 3, 1);

    private readonly Club _clubA = new ClubBuilder().WithId(1).Build();
    private readonly Club _clubB = new ClubBuilder().WithId(2).Build();

    [Fact]
    public void GivesNewClub_OnTheSwitchDate()
    {
        // Arrange
        ClubTimeline timeline = CreateTimeline();

        // Act
        int? club = timeline.ClubIdOn(Switched);

        // Assert
        club.ShouldBe(_clubB.ClubId);
    }

    [Fact]
    public void GivesOldClub_TheDayBeforeTheSwitch()
    {
        // Arrange
        ClubTimeline timeline = CreateTimeline();

        // Act
        int? club = timeline.ClubIdOn(Switched.AddDays(-1));

        // Assert
        club.ShouldBe(_clubA.ClubId);
    }

    [Fact]
    public void GivesNoClub_BeforeTheFirstEntry()
    {
        // Arrange
        ClubTimeline timeline = CreateTimeline();

        // Act
        int? club = timeline.ClubIdOn(Joined.AddDays(-1));

        // Assert
        club.ShouldBeNull();
    }

    [Fact]
    public void StaysIn_IsTrue_WhenInTheClubTodayAndNoLaterEntry()
    {
        // Arrange
        ClubTimeline timeline = CreateTimeline();

        // Act
        bool stays = timeline.StaysIn(_clubB.ClubId, Switched);

        // Assert
        stays.ShouldBeTrue();
    }

    [Fact]
    public void StaysIn_IsFalse_WhenInAnotherClubToday()
    {
        // Arrange
        ClubTimeline timeline = CreateTimeline();

        // Act
        bool stays = timeline.StaysIn(_clubA.ClubId, Switched);

        // Assert
        stays.ShouldBeFalse();
    }

    [Fact]
    public void StaysIn_IsFalse_WhenInNoClubToday()
    {
        // Arrange
        ClubTimeline timeline = CreateTimeline();

        // Act
        bool stays = timeline.StaysIn(_clubA.ClubId, Joined.AddDays(-1));

        // Assert
        stays.ShouldBeFalse();
    }

    [Fact]
    public void StaysIn_IsFalse_WhenALaterEntrySwitchesAway()
    {
        // Arrange
        ClubTimeline timeline = CreateTimeline();

        // Act
        bool stays = timeline.StaysIn(_clubA.ClubId, Switched.AddDays(-1));

        // Assert
        stays.ShouldBeFalse();
    }

    [Fact]
    public void StaysIn_IsFalse_WhenALaterEntrySwitchesAwayAndBack()
    {
        // Arrange
        ClubTimeline timeline = CreateTimeline(new DateOnly(2023, 6, 1));

        // Act
        bool stays = timeline.StaysIn(_clubA.ClubId, Switched.AddDays(-1));

        // Assert
        stays.ShouldBeFalse();
    }

    [Fact]
    public void NextSwitchAfter_GivesTheFirstLaterStartDate()
    {
        // Arrange
        ClubTimeline timeline = CreateTimeline(new DateOnly(2023, 6, 1));

        // Act
        DateOnly? next = timeline.NextSwitchAfter(Joined);

        // Assert
        next.ShouldBe(Switched);
    }

    [Fact]
    public void NextSwitchAfter_GivesNothing_WhenNoEntryStartsLater()
    {
        // Arrange
        ClubTimeline timeline = CreateTimeline();

        // Act
        DateOnly? next = timeline.NextSwitchAfter(Switched);

        // Assert
        next.ShouldBeNull();
    }

    private ClubTimeline CreateTimeline(DateOnly? returnedToA = null)
    {
        WebApi.Features.Athletes.Athlete athlete = ClubHistoryTestAthlete.CreateAthlete(_clubA, Joined);
        ClubHistoryTestAthlete.Add(athlete, _clubB, Switched);

        if (returnedToA is not null)
        {
            ClubHistoryTestAthlete.Add(athlete, _clubA, returnedToA.Value);
        }

        return ClubTimeline.Of(athlete.ClubHistory);
    }
}
