using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.UnitTests.Builders;
using KRAFT.Results.WebApi.UnitTests.Helpers;

using Shouldly;

namespace KRAFT.Results.WebApi.UnitTests.Features.Meets.MeetTests.Update;

public sealed class RaisesMeetResultInputsChangedEventTests
{
    private static readonly DateOnly StartDate = new(2025, 6, 1);

    [Fact]
    public void RaisesEventWithCalcPlacesTurnedOff_WhenCalcPlacesChangesFromTrueToFalse()
    {
        // Arrange
        User creator = new UserBuilder().Build();
        Meet meet = CreateMeet(creator, calcPlaces: true);
        ParticipationTestHelper.SetProperty(meet, nameof(Meet.MeetId), 42);

        // Act
        meet.Update(creator, MeetCategory.Powerlifting, title: "Test Meet", startDate: StartDate, calcPlaces: false, showTeamPoints: false);

        // Assert
        MeetResultInputsChangedEvent raisedEvent = meet.DomainEvents
            .OfType<MeetResultInputsChangedEvent>()
            .ShouldHaveSingleItem();
        raisedEvent.MeetId.ShouldBe(42);
        raisedEvent.CalcPlacesTurnedOff.ShouldBeTrue();
    }

    [Fact]
    public void RaisesEventWithCalcPlacesNotTurnedOff_WhenCalcPlacesChangesFromFalseToTrue()
    {
        // Arrange
        User creator = new UserBuilder().Build();
        Meet meet = CreateMeet(creator, calcPlaces: false);

        // Act
        meet.Update(creator, MeetCategory.Powerlifting, title: "Test Meet", startDate: StartDate, calcPlaces: true);

        // Assert
        meet.DomainEvents
            .OfType<MeetResultInputsChangedEvent>()
            .ShouldHaveSingleItem()
            .CalcPlacesTurnedOff.ShouldBeFalse();
    }

    [Fact]
    public void RaisesEvent_WhenCategoryChanges()
    {
        // Arrange
        User creator = new UserBuilder().Build();
        Meet meet = CreateMeet(creator);

        // Act
        meet.Update(creator, MeetCategory.Benchpress, title: "Test Meet", startDate: StartDate);

        // Assert
        meet.DomainEvents
            .OfType<MeetResultInputsChangedEvent>()
            .ShouldHaveSingleItem()
            .CalcPlacesTurnedOff.ShouldBeFalse();
    }

    [Fact]
    public void RaisesEvent_WhenStartDateChanges()
    {
        // Arrange
        User creator = new UserBuilder().Build();
        Meet meet = CreateMeet(creator);

        // Act
        meet.Update(creator, MeetCategory.Powerlifting, title: "Test Meet", startDate: StartDate.AddDays(1));

        // Assert
        meet.DomainEvents.OfType<MeetResultInputsChangedEvent>().ShouldHaveSingleItem();
    }

    [Fact]
    public void RaisesEvent_WhenIsRawChanges()
    {
        // Arrange
        User creator = new UserBuilder().Build();
        Meet meet = CreateMeet(creator);

        // Act
        meet.Update(creator, MeetCategory.Powerlifting, title: "Test Meet", startDate: StartDate, isRaw: true);

        // Assert
        meet.DomainEvents.OfType<MeetResultInputsChangedEvent>().ShouldHaveSingleItem();
    }

    [Fact]
    public void RaisesEvent_WhenRecordsPossibleChanges()
    {
        // Arrange
        User creator = new UserBuilder().Build();
        Meet meet = CreateMeet(creator);

        // Act
        meet.Update(creator, MeetCategory.Powerlifting, title: "Test Meet", startDate: StartDate, recordsPossible: false);

        // Assert
        meet.DomainEvents.OfType<MeetResultInputsChangedEvent>().ShouldHaveSingleItem();
    }

    [Fact]
    public void RaisesEventWithCalcPlacesNotTurnedOff_WhenPublishedResultsChanges()
    {
        // Arrange
        User creator = new UserBuilder().Build();
        Meet meet = CreateMeet(creator);

        // Act
        meet.Update(creator, MeetCategory.Powerlifting, title: "Test Meet", startDate: StartDate, publishedResults: false);

        // Assert
        meet.DomainEvents
            .OfType<MeetResultInputsChangedEvent>()
            .ShouldHaveSingleItem()
            .CalcPlacesTurnedOff.ShouldBeFalse();
    }

    [Fact]
    public void RaisesOneEvent_WhenSeveralResultInputsChange()
    {
        // Arrange
        User creator = new UserBuilder().Build();
        Meet meet = CreateMeet(creator);

        // Act
        meet.Update(
            creator,
            MeetCategory.Deadlift,
            title: "Test Meet",
            startDate: StartDate.AddDays(1),
            recordsPossible: false,
            isRaw: true);

        // Assert
        meet.DomainEvents.OfType<MeetResultInputsChangedEvent>().ShouldHaveSingleItem();
    }

    [Fact]
    public void DoesNotRaiseEvent_WhenNoResultInputChanges()
    {
        // Arrange
        User creator = new UserBuilder().Build();
        Meet meet = CreateMeet(creator, calcPlaces: true);

        // Act
        meet.Update(
            creator,
            MeetCategory.Powerlifting,
            title: "Renamed Meet",
            startDate: StartDate,
            endDate: StartDate.AddDays(2),
            calcPlaces: true,
            publishedResults: true,
            text: "New text",
            location: "Reykjavík");

        // Assert
        meet.DomainEvents
            .OfType<MeetResultInputsChangedEvent>()
            .ShouldBeEmpty();
    }

    [Fact]
    public void DoesNotRaiseEvent_WhenValidationFails()
    {
        // Arrange
        User creator = new UserBuilder().Build();
        Meet meet = CreateMeet(creator, calcPlaces: true);

        // Act — empty title fails validation
        meet.Update(
            creator,
            MeetCategory.Benchpress,
            title: string.Empty,
            startDate: StartDate,
            calcPlaces: false);

        // Assert
        meet.DomainEvents
            .OfType<MeetResultInputsChangedEvent>()
            .ShouldBeEmpty();
    }

    private static Meet CreateMeet(User creator, bool calcPlaces = true) =>
        Meet.Create(
            creator,
            MeetCategory.Powerlifting,
            title: "Test Meet",
            startDate: StartDate,
            takenSlugs: new HashSet<string>(),
            calcPlaces: calcPlaces,
            showTeamPoints: calcPlaces).FromResult();
}
