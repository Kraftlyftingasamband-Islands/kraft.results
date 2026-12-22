using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.UnitTests.Builders;

using Shouldly;

namespace KRAFT.Results.WebApi.UnitTests.Features.Meets.MeetTests.Update;

public sealed class RefusesContradictingTeamSettingsTests
{
    private static readonly DateOnly StartDate = new(2025, 6, 1);

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void ReturnsInternationalError_WhenInternationalMeetHasTeamSettings(bool isInTeamCompetition, bool showTeamPoints)
    {
        // Arrange
        Meet meet = CreateMeet();

        // Act
        Result result = Update(meet, isInternational: true, calcPlaces: true, isInTeamCompetition, showTeamPoints);

        // Assert
        result.IsFailure.ShouldBeTrue();
        result.Error.ShouldBe(MeetErrors.TeamSettingsOnInternationalMeet);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void ReturnsCalcPlacesError_WhenMeetWithoutCalcPlacesHasTeamSettings(bool isInTeamCompetition, bool showTeamPoints)
    {
        // Arrange
        Meet meet = CreateMeet();

        // Act
        Result result = Update(meet, isInternational: false, calcPlaces: false, isInTeamCompetition, showTeamPoints);

        // Assert
        result.IsFailure.ShouldBeTrue();
        result.Error.ShouldBe(MeetErrors.TeamSettingsWithoutCalcPlaces);
    }

    [Fact]
    public void ReturnsInternationalError_WhenBothCausesApply()
    {
        // Arrange
        Meet meet = CreateMeet();

        // Act
        Result result = Update(meet, isInternational: true, calcPlaces: false, isInTeamCompetition: true, showTeamPoints: true);

        // Assert
        result.Error.ShouldBe(MeetErrors.TeamSettingsOnInternationalMeet);
    }

    [Fact]
    public void LeavesMeetUnchanged_WhenRefused()
    {
        // Arrange
        Meet meet = CreateMeet();

        // Act
        Update(meet, isInternational: true, calcPlaces: true, isInTeamCompetition: true, showTeamPoints: true);

        // Assert
        meet.IsInternational.ShouldBeFalse();
        meet.IsInTeamCompetition.ShouldBeTrue();
        meet.DomainEvents.OfType<MeetResultInputsChangedEvent>().ShouldBeEmpty();
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public void UpdatesMeet_WhenTeamSettingsAreOff(bool isInternational, bool calcPlaces)
    {
        // Arrange
        Meet meet = CreateMeet();

        // Act
        Result result = Update(meet, isInternational, calcPlaces, isInTeamCompetition: false, showTeamPoints: false);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        meet.IsInternational.ShouldBe(isInternational);
        meet.CalcPlaces.ShouldBe(calcPlaces);
    }

    [Fact]
    public void UpdatesMeet_WhenDomesticMeetShowsTeamPointsOutsideTeamCompetition()
    {
        // Arrange
        Meet meet = CreateMeet();

        // Act
        Result result = Update(meet, isInternational: false, calcPlaces: true, isInTeamCompetition: false, showTeamPoints: true);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        meet.ShowTeamPoints.ShouldBeTrue();
        meet.IsInTeamCompetition.ShouldBeFalse();
    }

    private static Meet CreateMeet() =>
        Meet.Create(
            new UserBuilder().Build(),
            MeetCategory.Powerlifting,
            title: "Test Meet",
            startDate: StartDate,
            takenSlugs: new HashSet<string>(),
            isInTeamCompetition: true,
            showTeamPoints: true).FromResult();

    private static Result Update(Meet meet, bool isInternational, bool calcPlaces, bool isInTeamCompetition, bool showTeamPoints) =>
        meet.Update(
            new UserBuilder().Build(),
            MeetCategory.Powerlifting,
            title: "Test Meet",
            startDate: StartDate,
            calcPlaces: calcPlaces,
            isInTeamCompetition: isInTeamCompetition,
            showTeamPoints: showTeamPoints,
            isInternational: isInternational);
}
