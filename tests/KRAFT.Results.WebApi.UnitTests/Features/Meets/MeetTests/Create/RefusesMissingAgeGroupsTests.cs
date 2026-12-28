using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.UnitTests.Builders;

using Shouldly;

namespace KRAFT.Results.WebApi.UnitTests.Features.Meets.MeetTests.Create;

public sealed class RefusesMissingAgeGroupsTests
{
    private static readonly DateOnly StartDate = new(2027, 2, 6);

    [Theory]
    [InlineData(MeetAgeGroups.None, false)]
    [InlineData((MeetAgeGroups)8, false)]
    [InlineData(MeetAgeGroups.Open | (MeetAgeGroups)16, false)]
    [InlineData(MeetAgeGroups.None, true)]
    public void ReturnsAgeGroupsRequired_WhenNoGroupOrUndefinedBits(MeetAgeGroups ageGroups, bool isInternational)
    {
        // Act
        Result<Meet> result = Create(ageGroups, isInternational);

        // Assert
        result.IsFailure.ShouldBeTrue();
        result.Error.ShouldBe(MeetErrors.AgeGroupsRequired);
    }

    [Fact]
    public void StoresGivenGroups()
    {
        // Act
        Meet meet = Create(MeetAgeGroups.Juniors | MeetAgeGroups.Masters, isInternational: false).FromResult();

        // Assert
        meet.AgeGroups.ShouldBe(MeetAgeGroups.Juniors | MeetAgeGroups.Masters);
    }

    [Fact]
    public void StoresOpen_WhenNoGroupsAreGiven()
    {
        // Act
        Meet meet = Meet.Create(
            new UserBuilder().Build(),
            MeetCategory.Powerlifting,
            title: "Test Meet",
            startDate: StartDate,
            takenSlugs: new HashSet<string>()).FromResult();

        // Assert
        meet.AgeGroups.ShouldBe(MeetAgeGroups.Open);
    }

    private static Result<Meet> Create(MeetAgeGroups ageGroups, bool isInternational) =>
        Meet.Create(
            new UserBuilder().Build(),
            MeetCategory.Powerlifting,
            title: "Test Meet",
            startDate: StartDate,
            takenSlugs: new HashSet<string>(),
            showTeamPoints: !isInternational,
            isInternational: isInternational,
            ageGroups: ageGroups);
}
