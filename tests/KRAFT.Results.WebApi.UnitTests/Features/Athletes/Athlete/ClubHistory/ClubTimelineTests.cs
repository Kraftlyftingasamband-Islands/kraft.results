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

    private ClubTimeline CreateTimeline()
    {
        WebApi.Features.Athletes.Athlete athlete = ClubHistoryTestAthlete.CreateAthlete(_clubA, Joined);
        ClubHistoryTestAthlete.Add(athlete, _clubB, Switched);
        return ClubTimeline.Of(athlete.ClubHistory);
    }
}
