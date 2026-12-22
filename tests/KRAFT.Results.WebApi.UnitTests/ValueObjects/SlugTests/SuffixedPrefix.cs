using KRAFT.Results.WebApi.ValueObjects;

using Shouldly;

namespace KRAFT.Results.WebApi.UnitTests.ValueObjects.SlugTests;

public sealed class SuffixedPrefix
{
    private const int MaxLength = 100;

    public static TheoryData<string> Values =>
    [
        "meet-2025",
        new string('a', MaxLength),
        new string('a', MaxLength - 5) + "-bbbb",
    ];

    [Theory]
    [MemberData(nameof(Values))]
    public void IsPrefixOfSlugAndEverySuffixedSlug(string value)
    {
        // Arrange
        Slug slug = Slug.Create(value);
        HashSet<string> taken = [slug.Value];
        List<string> chosen = [slug.Value];

        for (int i = 0; i < 20; i++)
        {
            string next = slug.WithFirstFreeSuffix(taken, MaxLength).Value;
            taken.Add(next);
            chosen.Add(next);
        }

        // Act
        string prefix = slug.SuffixedPrefix(MaxLength);

        // Assert
        chosen.ShouldAllBe(s => s.StartsWith(prefix, StringComparison.Ordinal));
    }
}
