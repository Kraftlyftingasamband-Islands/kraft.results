using KRAFT.Results.Web.Client;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests;

public sealed class DisplayFormatTests
{
    [Theory]
    [InlineData(220.5, "220,5")]
    [InlineData(200.0, "200,0")]
    [InlineData(1057.5, "1057,5")]
    public void WhenWeightFormatted_UsesOneDecimalWithCommaAndNoThousandsSeparator(
        double input,
        string expected)
    {
        // Arrange
        decimal value = (decimal)input;

        // Act
        string result = DisplayFormat.Weight(value);

        // Assert
        result.ShouldBe(expected);
    }

    [Theory]
    [InlineData(200.0, "200,0")]
    [InlineData(102.5, "102,5")]
    [InlineData(102.25, "102,25")]
    [InlineData(102.345, "102,35")]
    public void WhenAttemptWeightFormatted_KeepsTheStoredHundredthsWithComma(double input, string expected)
    {
        // Arrange
        decimal value = (decimal)input;

        // Act
        string result = DisplayFormat.AttemptWeight(value);

        // Assert
        result.ShouldBe(expected);
    }

    [Theory]
    [InlineData(450.0, "450")]
    [InlineData(82.5, "82,5")]
    [InlineData(1050.0, "1050")]
    public void WhenAxisTickFormatted_DropsTrailingZerosWithCommaAndNoThousandsSeparator(double input, string expected)
    {
        // Arrange
        decimal value = (decimal)input;

        // Act
        string result = DisplayFormat.AxisTick(value);

        // Assert
        result.ShouldBe(expected);
    }

    [Theory]
    [InlineData(25.0, "25")]
    [InlineData(2.5, "2,5")]
    [InlineData(1.25, "1,25")]
    [InlineData(0.5, "0,5")]
    public void WhenDiscWeightFormatted_DropsTrailingZerosWithComma(double input, string expected)
    {
        // Arrange
        decimal value = (decimal)input;

        // Act
        string result = DisplayFormat.DiscWeight(value);

        // Assert
        result.ShouldBe(expected);
    }

    [Theory]
    [InlineData(12.345, "12.35")]
    [InlineData(250.0, "250")]
    public void WhenSvgNumberFormatted_UsesInvariantDotSeparatorWhateverTheCulture(double input, string expected)
    {
        // Act
        string result = DisplayFormat.SvgNumber(input);

        // Assert
        result.ShouldBe(expected);
    }

    [Theory]
    [InlineData(82.5, "82,50")]
    [InlineData(82.0, "82,00")]
    public void WhenBodyWeightFormatted_UsesTwoDecimalsWithComma(double input, string expected)
    {
        // Arrange
        decimal value = (decimal)input;

        // Act
        string result = DisplayFormat.BodyWeight(value);

        // Assert
        result.ShouldBe(expected);
    }

    [Theory]
    [InlineData(512.3, "512,30")]
    [InlineData(100.0, "100,00")]
    public void WhenPointsFormatted_UsesTwoDecimalsWithComma(double input, string expected)
    {
        // Arrange
        decimal value = (decimal)input;

        // Act
        string result = DisplayFormat.Points(value);

        // Assert
        result.ShouldBe(expected);
    }

    [Fact]
    public void WhenDateOnlyFormatted_UsesIcelandicDotSeparatedDate()
    {
        // Arrange
        DateOnly date = new(2024, 3, 15);

        // Act
        string result = DisplayFormat.Date(date);

        // Assert
        result.ShouldBe("15.03.2024");
    }

    [Theory]
    [InlineData(14, 5, "14:05")]
    [InlineData(9, 0, "09:00")]
    public void WhenTimeFormatted_UsesTwentyFourHourClockWithColon(int hour, int minute, string expected)
    {
        // Act
        string result = DisplayFormat.Time(new DateTime(2026, 12, 27, hour, minute, 0, DateTimeKind.Utc));

        // Assert
        result.ShouldBe(expected);
    }

    [Fact]
    public void WhenDateTimeFormatted_UsesIcelandicDotSeparatedDate()
    {
        // Arrange
        DateTime date = new(2024, 3, 15, 10, 30, 0, DateTimeKind.Utc);

        // Act
        string result = DisplayFormat.Date(date);

        // Assert
        result.ShouldBe("15.03.2024");
    }

    [Fact]
    public void WhenMonthYearFormatted_UsesIcelandicAbbreviatedMonthName()
    {
        // Arrange
        DateOnly date = new(2024, 3, 15);

        // Act
        string result = DisplayFormat.MonthYear(date);

        // Assert
        result.ShouldBe("mar. 2024");
    }

    [Theory]
    [InlineData(2027, 1, 23, "23", "jan.")]
    [InlineData(2027, 2, 6, "6", "feb.")]
    [InlineData(2026, 11, 9, "9", "nóv.")]
    public void WhenDayMonthFormatted_ReturnsDayWithoutLeadingZeroAndAbbreviatedMonth(int year, int month, int day, string expectedDay, string expectedMonth)
    {
        // Arrange
        DateOnly date = new(year, month, day);

        // Act
        (string Day, string Month) result = DisplayFormat.DayMonth(date);

        // Assert
        result.Day.ShouldBe(expectedDay);
        result.Month.ShouldBe(expectedMonth);
    }

    [Theory]
    [InlineData(2027, 1, 23, "2027-01-23")]
    [InlineData(2027, 2, 6, "2027-02-06")]
    [InlineData(2026, 11, 9, "2026-11-09")]
    public void WhenIsoDateFormatted_ReturnsYearMonthDay(int year, int month, int day, string expected)
    {
        // Arrange
        DateOnly date = new(year, month, day);

        // Act
        string result = DisplayFormat.IsoDate(date);

        // Assert
        result.ShouldBe(expected);
    }

    [Theory]
    [InlineData(1, "Janúar")]
    [InlineData(8, "Ágúst")]
    public void WhenMonthNameFormatted_UsesIcelandicFullMonthName(int month, string expected)
    {
        // Arrange
        DateOnly date = new(2024, month, 15);

        // Act
        string result = DisplayFormat.MonthName(date);

        // Assert
        result.ShouldBe(expected);
    }

    [Theory]
    [InlineData(1, 2027, "Janúar 2027")]
    [InlineData(10, 2026, "Október 2026")]
    public void WhenMonthNameYearFormatted_UsesCapitalisedMonthAndYear(int month, int year, string expected)
    {
        // Arrange
        DateOnly date = new(year, month, 15);

        // Act
        string result = DisplayFormat.MonthNameYear(date);

        // Assert
        result.ShouldBe(expected);
    }

    [Theory]
    [InlineData("147,5", true, 147.5)]
    [InlineData("147.5", true, 147.5)]
    [InlineData("1057,5", true, 1057.5)]
    [InlineData("200", true, 200.0)]
    [InlineData("-147,5", true, -147.5)]
    [InlineData("-147.5", true, -147.5)]
    [InlineData(".5", true, 0.5)]
    public void WhenInputIsValid_TryParseWeightReturnsTrueAndParsedValue(
        string input,
        bool expectedSuccess,
        double expectedValue)
    {
        // Arrange
        // (input supplied by theory)

        // Act
        bool success = DisplayFormat.TryParseWeight(input, out decimal parsed);

        // Assert
        success.ShouldBe(expectedSuccess);
        parsed.ShouldBe((decimal)expectedValue);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("abc")]
    [InlineData("1.500,5")]
    public void WhenInputIsInvalid_TryParseWeightReturnsFalse(string? input)
    {
        // Arrange
        // (input supplied by theory)

        // Act
        bool success = DisplayFormat.TryParseWeight(input, out decimal parsed);

        // Assert
        success.ShouldBeFalse();
        parsed.ShouldBe(0m);
    }

    [Theory]
    [InlineData(1, "1 keppandi")]
    [InlineData(11, "11 keppendur")]
    [InlineData(21, "21 keppandi")]
    [InlineData(111, "111 keppendur")]
    [InlineData(18, "18 keppendur")]
    public void WhenAthleteCountFormatted_UsesSingularForNumbersEndingInOneButNotEleven(int count, string expected)
    {
        // Act
        string result = DisplayFormat.AthleteCount(count);

        // Assert
        result.ShouldBe(expected);
    }

    [Theory]
    [InlineData(999, "999")]
    [InlineData(2114, "2.114")]
    public void WhenCountFormatted_GroupsThousandsWithADot(int count, string expected)
    {
        // Act
        string result = DisplayFormat.Count(count);

        // Assert
        result.ShouldBe(expected);
    }

    [Theory]
    [InlineData(0, "0 virkir")]
    [InlineData(1, "1 virkur")]
    [InlineData(11, "11 virkir")]
    [InlineData(21, "21 virkur")]
    [InlineData(111, "111 virkir")]
    public void WhenActiveAthleteCountFormatted_UsesSingularForNumbersEndingInOneButNotEleven(int count, string expected)
    {
        // Act
        string result = DisplayFormat.ActiveAthleteCount(count);

        // Assert
        result.ShouldBe(expected);
    }

    [Theory]
    [InlineData(1, "1 skráður")]
    [InlineData(11, "11 skráðir")]
    [InlineData(21, "21 skráður")]
    [InlineData(111, "111 skráðir")]
    [InlineData(18, "18 skráðir")]
    public void WhenRegistrationCountFormatted_UsesSingularForNumbersEndingInOneButNotEleven(int count, string expected)
    {
        // Act
        string result = DisplayFormat.RegistrationCount(count);

        // Assert
        result.ShouldBe(expected);
    }

    [Theory]
    [InlineData(2026, 5, 23, "23.")]
    [InlineData(2026, 2, 1, "1.")]
    public void WhenDayOfMonthFormatted_ReturnsDayWithoutLeadingZeroAndPeriod(int year, int month, int day, string expected)
    {
        // Act
        string result = DisplayFormat.DayOfMonth(new DateOnly(year, month, day));

        // Assert
        result.ShouldBe(expected);
    }

    [Theory]
    [InlineData(2026, 5, 23, "lau.")]
    [InlineData(2026, 2, 9, "mán.")]
    [InlineData(2026, 1, 18, "sun.")]
    public void WhenWeekdayShortFormatted_ReturnsAbbreviatedIcelandicWeekday(int year, int month, int day, string expected)
    {
        // Act
        string result = DisplayFormat.WeekdayShort(new DateOnly(year, month, day));

        // Assert
        result.ShouldBe(expected);
    }

    [Theory]
    [InlineData(2026, 2, 14, "14. feb.")]
    [InlineData(2026, 5, 10, "10. maí")]
    [InlineData(2026, 9, 6, "6. sep.")]
    public void WhenDayMonthShortFormatted_ReturnsDayAndAbbreviatedMonth(int year, int month, int day, string expected)
    {
        // Act
        string result = DisplayFormat.DayMonthShort(new DateOnly(year, month, day));

        // Assert
        result.ShouldBe(expected);
    }

    [Theory]
    [InlineData(2026, 12, 21, "21. desember")]
    [InlineData(2026, 5, 1, "1. maí")]
    [InlineData(2027, 2, 9, "9. febrúar")]
    public void WhenDayMonthLongFormatted_ReturnsDayAndFullLowercaseMonth(int year, int month, int day, string expected)
    {
        // Act
        string result = DisplayFormat.DayMonthLong(new DateOnly(year, month, day));

        // Assert
        result.ShouldBe(expected);
    }

    [Fact]
    public void WhenWeekdayAndDateFormatted_ReturnsTheAbbreviatedWeekdayAndTheFullDate()
    {
        // Act
        string result = DisplayFormat.WeekdayAndDate(new DateOnly(2027, 4, 24));

        // Assert
        result.ShouldBe("lau. 24.04.2027");
    }

    [Theory]
    [InlineData(350, "5 klst. og 50 mín.")]
    [InlineData(300, "5 klst.")]
    [InlineData(50, "50 mín.")]
    public void WhenHoursAndMinutesFormatted_LeavesOutTheZeroPart(int minutes, string expected)
    {
        // Act
        string result = DisplayFormat.HoursAndMinutes(TimeSpan.FromMinutes(minutes));

        // Assert
        result.ShouldBe(expected);
    }
}
