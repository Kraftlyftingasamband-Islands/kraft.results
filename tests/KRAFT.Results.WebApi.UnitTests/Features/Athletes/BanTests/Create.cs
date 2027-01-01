using System.Globalization;

using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Athletes;

using Shouldly;

namespace KRAFT.Results.WebApi.UnitTests.Features.Athletes.BanTests;

public sealed class Create
{
    [Fact]
    public void WhenValidDates_ReturnsBanStoredAtMidnight()
    {
        // Act
        Result<Ban> result = Ban.Create(1, new DateOnly(2025, 1, 1), new DateOnly(2025, 12, 31));

        // Assert
        result.IsSuccess.ShouldBeTrue();
        Ban ban = result.FromResult();
        ban.AthleteId.ShouldBe(1);
        ban.FromDate.ShouldBe(new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Unspecified));
        ban.ToDate.ShouldBe(new DateTime(2025, 12, 31, 0, 0, 0, DateTimeKind.Unspecified));
    }

    [Theory]
    [InlineData("2025-06-15", "2025-06-15")]
    [InlineData("1900-01-01", "2100-12-31")]
    public void WhenPeriodIsAllowed_Succeeds(string from, string to)
    {
        // Act
        Result<Ban> result = Ban.Create(1, Parse(from), Parse(to));

        // Assert
        result.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void WhenFromDateAfterToDate_ReturnsFailure()
    {
        // Act
        Result<Ban> result = Ban.Create(1, new DateOnly(2200, 1, 1), new DateOnly(1800, 1, 1));

        // Assert
        result.IsFailure.ShouldBeTrue();
        result.Error.ShouldBe(BanErrors.FromDateAfterToDate);
    }

    [Theory]
    [InlineData("1899-12-31", "2025-01-01")]
    [InlineData("2025-01-01", "2101-01-01")]
    public void WhenADateIsOutOfRange_ReturnsFailure(string from, string to)
    {
        // Act
        Result<Ban> result = Ban.Create(1, Parse(from), Parse(to));

        // Assert
        result.IsFailure.ShouldBeTrue();
        result.Error.ShouldBe(BanErrors.DateOutOfRange);
    }

    private static DateOnly Parse(string date) => DateOnly.Parse(date, CultureInfo.InvariantCulture);
}
