using KRAFT.Results.WebApi.ValueObjects;

using Shouldly;

namespace KRAFT.Results.WebApi.UnitTests.ValueObjects.SlugTests;

public sealed class WithFirstFreeSuffix
{
    private const int MaxLength = 100;

    [Fact]
    public void ReturnsSameSlug_WhenSlugIsFree()
    {
        // Arrange
        Slug slug = Slug.Create("meet 2025");
        HashSet<string> taken = ["other-meet-2025"];

        // Act
        Slug result = slug.WithFirstFreeSuffix(taken, MaxLength);

        // Assert
        result.Value.ShouldBe("meet-2025");
    }

    [Fact]
    public void AppendsTwo_WhenSlugIsTaken()
    {
        // Arrange
        Slug slug = Slug.Create("meet 2025");
        HashSet<string> taken = ["meet-2025"];

        // Act
        Slug result = slug.WithFirstFreeSuffix(taken, MaxLength);

        // Assert
        result.Value.ShouldBe("meet-2025-2");
    }

    [Fact]
    public void TakesNextNumber_WhenSuffixedSlugIsTaken()
    {
        // Arrange
        Slug slug = Slug.Create("meet 2025");
        HashSet<string> taken = ["meet-2025", "meet-2025-2", "meet-2025-3"];

        // Act
        Slug result = slug.WithFirstFreeSuffix(taken, MaxLength);

        // Assert
        result.Value.ShouldBe("meet-2025-4");
    }

    [Fact]
    public void TakesFirstGap_WhenLowerSuffixIsFree()
    {
        // Arrange
        Slug slug = Slug.Create("meet 2025");
        HashSet<string> taken = ["meet-2025", "meet-2025-3"];

        // Act
        Slug result = slug.WithFirstFreeSuffix(taken, MaxLength);

        // Assert
        result.Value.ShouldBe("meet-2025-2");
    }

    [Fact]
    public void ShortensBaseNotSuffix_WhenSuffixedSlugWouldExceedMaxLength()
    {
        // Arrange
        string baseValue = new('a', MaxLength);
        Slug slug = Slug.Create(baseValue);
        HashSet<string> taken = [baseValue];

        // Act
        Slug result = slug.WithFirstFreeSuffix(taken, MaxLength);

        // Assert
        result.Value.ShouldBe(new string('a', MaxLength - 2) + "-2");
    }

    [Fact]
    public void TrimsTrailingHyphenOfShortenedBase()
    {
        // Arrange
        string baseValue = new string('a', MaxLength - 3) + "-bbb";
        Slug slug = Slug.Create(baseValue);
        HashSet<string> taken = [baseValue];

        // Act
        Slug result = slug.WithFirstFreeSuffix(taken, MaxLength);

        // Assert
        result.Value.ShouldBe(new string('a', MaxLength - 3) + "-2");
    }

    [Fact]
    public void ShortensBaseFurther_WhenSuffixGrowsByADigit()
    {
        // Arrange
        string baseValue = new('a', MaxLength);
        HashSet<string> taken = [baseValue];

        for (int n = 2; n <= 9; n++)
        {
            taken.Add(new string('a', MaxLength - 2) + $"-{n}");
        }

        Slug slug = Slug.Create(baseValue);

        // Act
        Slug result = slug.WithFirstFreeSuffix(taken, MaxLength);

        // Assert
        result.Value.ShouldBe(new string('a', MaxLength - 3) + "-10");
    }
}
