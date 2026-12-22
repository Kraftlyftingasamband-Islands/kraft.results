using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.UnitTests.Builders;

using Shouldly;

namespace KRAFT.Results.WebApi.UnitTests.Features.Meets.MeetTests.Create;

public sealed class ChoosesSlugTests
{
    private static readonly DateOnly StartDate = new(2025, 6, 1);

    [Fact]
    public void UsesTitleAndYear_WhenSlugIsFree()
    {
        // Arrange
        User creator = new UserBuilder().Build();

        // Act
        Meet meet = Meet.Create(creator, MeetCategory.Powerlifting, "Test Meet", StartDate, new HashSet<string>()).FromResult();

        // Assert
        meet.Slug.ShouldBe("test-meet-2025");
    }

    [Fact]
    public void AppendsFirstFreeSuffix_WhenSlugIsTaken()
    {
        // Arrange
        User creator = new UserBuilder().Build();
        HashSet<string> taken = ["test-meet-2025", "test-meet-2025-2"];

        // Act
        Meet meet = Meet.Create(creator, MeetCategory.Powerlifting, "Test Meet", StartDate, taken).FromResult();

        // Assert
        meet.Slug.ShouldBe("test-meet-2025-3");
    }

    [Fact]
    public void KeepsSuffixedSlugWithinMaxLength()
    {
        // Arrange
        User creator = new UserBuilder().Build();
        string title = new('a', Meet.SlugMaxLength - " 2025".Length);
        HashSet<string> taken = [$"{title}-2025"];

        // Act
        Meet meet = Meet.Create(creator, MeetCategory.Powerlifting, title, StartDate, taken).FromResult();

        // Assert
        meet.Slug.Length.ShouldBe(Meet.SlugMaxLength);
        meet.Slug.ShouldEndWith("-2");
    }
}
