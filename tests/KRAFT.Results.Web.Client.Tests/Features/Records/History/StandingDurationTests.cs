using System.Globalization;

using KRAFT.Results.Web.Client.Features.Records.History;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Records.History;

public sealed class StandingDurationTests
{
    [Theory]
    [InlineData("2026-12-01", "2026-12-22", "21 dag")]
    [InlineData("2026-12-11", "2026-12-22", "11 daga")]
    [InlineData("2026-12-20", "2026-12-22", "2 daga")]
    [InlineData("2026-11-23", "2026-12-22", "29 daga")]
    [InlineData("2026-11-22", "2026-12-22", "1 mánuð")]
    [InlineData("2026-07-22", "2026-12-22", "5 mánuði")]
    [InlineData("2025-12-22", "2026-12-22", "1 ár")]
    [InlineData("2024-09-22", "2026-12-22", "2 ár og 3 mánuði")]
    [InlineData("2005-11-22", "2026-12-22", "21 ár og 1 mánuð")]
    [InlineData("2015-01-22", "2026-12-22", "11 ár og 11 mánuði")]
    public void Describe_UsesDaysUnderAMonth_OtherwiseYearsAndMonths(string since, string today, string expected)
    {
        // Act
        string duration = StandingDuration.Describe(
            DateOnly.Parse(since, CultureInfo.InvariantCulture),
            DateOnly.Parse(today, CultureInfo.InvariantCulture));

        // Assert
        duration.ShouldBe(expected);
    }
}
