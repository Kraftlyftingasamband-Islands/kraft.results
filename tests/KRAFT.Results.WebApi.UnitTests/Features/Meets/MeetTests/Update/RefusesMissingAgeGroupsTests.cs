using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.UnitTests.Builders;

using Shouldly;

namespace KRAFT.Results.WebApi.UnitTests.Features.Meets.MeetTests.Update;

public sealed class RefusesMissingAgeGroupsTests
{
    private static readonly DateOnly StartDate = new(2027, 2, 6);

    [Theory]
    [InlineData(MeetAgeGroups.None, false)]
    [InlineData((MeetAgeGroups)8, false)]
    [InlineData(MeetAgeGroups.Juniors | (MeetAgeGroups)32, false)]
    [InlineData(MeetAgeGroups.None, true)]
    public void ReturnsAgeGroupsRequired_WhenNoGroupOrUndefinedBits(MeetAgeGroups ageGroups, bool isInternational)
    {
        // Arrange
        Meet meet = CreateMeet();

        // Act
        Result result = Update(meet, "Test Meet", ageGroups, isInternational);

        // Assert
        result.IsFailure.ShouldBeTrue();
        result.Error.ShouldBe(MeetErrors.AgeGroupsRequired);
    }

    [Fact]
    public void LeavesMeetUnchanged_WhenRefused()
    {
        // Arrange
        Meet meet = CreateMeet();

        // Act
        Update(meet, "Renamed Meet", MeetAgeGroups.None, isInternational: false);

        // Assert
        meet.Title.ShouldBe("Test Meet");
        meet.AgeGroups.ShouldBe(MeetAgeGroups.Masters);
    }

    [Fact]
    public void StoresGivenGroups()
    {
        // Arrange
        Meet meet = CreateMeet();

        // Act
        Update(meet, "Test Meet", MeetAgeGroups.Juniors | MeetAgeGroups.Open, isInternational: false);

        // Assert
        meet.AgeGroups.ShouldBe(MeetAgeGroups.Juniors | MeetAgeGroups.Open);
    }

    private static Meet CreateMeet() =>
        Meet.Create(
            new UserBuilder().Build(),
            MeetCategory.Powerlifting,
            title: "Test Meet",
            startDate: StartDate,
            takenSlugs: new HashSet<string>(),
            ageGroups: MeetAgeGroups.Masters).FromResult();

    private static Result Update(Meet meet, string title, MeetAgeGroups ageGroups, bool isInternational) =>
        meet.Update(
            new UserBuilder().Build(),
            MeetCategory.Powerlifting,
            title: title,
            startDate: StartDate,
            showTeamPoints: !isInternational,
            isInternational: isInternational,
            ageGroups: ageGroups);
}
