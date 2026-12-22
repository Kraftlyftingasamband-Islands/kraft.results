using KRAFT.Results.WebApi.Features.Meets;

using Shouldly;

namespace KRAFT.Results.WebApi.UnitTests.Features.Meets.MeetCategoryExtensionsTests;

public sealed class ToShortDisplayName
{
    [Theory]
    [InlineData((int)MeetCategory.Powerlifting, "Kraftlyftingar")]
    [InlineData((int)MeetCategory.Benchpress, "Bekkpressa")]
    [InlineData((int)MeetCategory.Deadlift, "Réttstöðulyfta")]
    [InlineData((int)MeetCategory.PushPull, "Bekkpressa og réttstaða")]
    public void ReturnsTypeNameWithoutSingleLiftSuffix(int category, string expected)
    {
        // Act
        string result = ((MeetCategory)category).ToShortDisplayName();

        // Assert
        result.ShouldBe(expected);
    }
}
