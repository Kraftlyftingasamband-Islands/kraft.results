using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.UnitTests.Builders;

using Shouldly;

namespace KRAFT.Results.WebApi.UnitTests.Features.Meets.MeetTests.Create;

public sealed class RefusesContradictingTeamSettingsTests
{
    private static readonly DateOnly StartDate = new(2025, 6, 1);

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void ReturnsInternationalError_WhenInternationalMeetHasTeamSettings(bool isInTeamCompetition, bool showTeamPoints)
    {
        // Act
        Result<Meet> result = Create(isInternational: true, calcPlaces: true, isInTeamCompetition, showTeamPoints);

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
        // Act
        Result<Meet> result = Create(isInternational: false, calcPlaces: false, isInTeamCompetition, showTeamPoints);

        // Assert
        result.IsFailure.ShouldBeTrue();
        result.Error.ShouldBe(MeetErrors.TeamSettingsWithoutCalcPlaces);
    }

    [Fact]
    public void ReturnsInternationalError_WhenBothCausesApply()
    {
        // Act
        Result<Meet> result = Create(isInternational: true, calcPlaces: false, isInTeamCompetition: true, showTeamPoints: true);

        // Assert
        result.Error.ShouldBe(MeetErrors.TeamSettingsOnInternationalMeet);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public void CreatesMeet_WhenTeamSettingsAreOff(bool isInternational, bool calcPlaces)
    {
        // Act
        Result<Meet> result = Create(isInternational, calcPlaces, isInTeamCompetition: false, showTeamPoints: false);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        result.FromResult().IsInternational.ShouldBe(isInternational);
        result.FromResult().CalcPlaces.ShouldBe(calcPlaces);
    }

    [Fact]
    public void CreatesMeet_WhenDomesticMeetShowsTeamPointsOutsideTeamCompetition()
    {
        // Act
        Result<Meet> result = Create(isInternational: false, calcPlaces: true, isInTeamCompetition: false, showTeamPoints: true);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        result.FromResult().ShowTeamPoints.ShouldBeTrue();
    }

    private static Result<Meet> Create(bool isInternational, bool calcPlaces, bool isInTeamCompetition, bool showTeamPoints)
    {
        User creator = new UserBuilder().Build();

        return Meet.Create(
            creator,
            MeetCategory.Powerlifting,
            title: "Test Meet",
            startDate: StartDate,
            takenSlugs: new HashSet<string>(),
            calcPlaces: calcPlaces,
            isInTeamCompetition: isInTeamCompetition,
            showTeamPoints: showTeamPoints,
            isInternational: isInternational);
    }
}
