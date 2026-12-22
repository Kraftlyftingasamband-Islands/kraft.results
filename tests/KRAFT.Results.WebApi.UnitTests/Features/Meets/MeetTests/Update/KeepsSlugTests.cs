using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.UnitTests.Builders;

using Shouldly;

namespace KRAFT.Results.WebApi.UnitTests.Features.Meets.MeetTests.Update;

public sealed class KeepsSlugTests
{
    [Fact]
    public void KeepsSlug_WhenTitleAndStartDateChange()
    {
        // Arrange
        User creator = new UserBuilder().Build();
        Meet meet = Meet.Create(creator, MeetCategory.Powerlifting, "Test Meet", new DateOnly(2025, 6, 1), new HashSet<string>()).FromResult();

        // Act
        meet.Update(creator, MeetCategory.Powerlifting, title: "Renamed Meet", startDate: new DateOnly(2026, 1, 1));

        // Assert
        meet.Slug.ShouldBe("test-meet-2025");
    }
}
