using System.Globalization;

using KRAFT.Results.WebApi.Features.Eras;
using KRAFT.Results.WebApi.ValueObjects;

using Microsoft.EntityFrameworkCore.Migrations;

using Shouldly;

namespace KRAFT.Results.WebApi.UnitTests.Features.Eras;

public sealed class StartNewEraInputTests
{
    private static readonly DateOnly StartDate = new(2028, 1, 1);
    private static readonly DateOnly EndDate = new(2099, 12, 31);

    private readonly MigrationBuilder _migrationBuilder = new("Microsoft.EntityFrameworkCore.SqlServer");

    public static TheoryData<string, string> InvalidEraTexts => new()
    {
        { string.Empty, "new-era" },
        { "  ", "new-era" },
        { new string('a', 51), "new-era" },
        { "New Era", string.Empty },
        { "New Era", "  " },
        { "New Era", new string('a', 51) },
    };

    public static TheoryData<string, string> InvalidClassTexts => new()
    {
        { string.Empty, "83-m" },
        { "  ", "83-m" },
        { new string('a', 51), "83-m" },
        { "83", string.Empty },
        { "83", "  " },
        { "83", new string('a', 21) },
    };

    public static TheoryData<string> InvalidReplacedEraTitles => [string.Empty, "  ", new string('a', 51)];

    [Fact]
    public void AddsOneOperation_WhenTextsHaveTheGreatestLength()
    {
        // Arrange
        NewEra era = new(new string('a', 50), new string('b', 50), StartDate, StartDate.AddDays(1));
        NewWeightClass weightClass = new(Gender.Male, new string('c', 50), new string('d', 20), 74.01m, 74.02m, juniorsOnly: false);

        // Act
        _migrationBuilder.StartNewEra(era, [weightClass], new string('e', 50));

        // Assert
        _migrationBuilder.Operations.Count.ShouldBe(1);
    }

    [Theory]
    [MemberData(nameof(InvalidEraTexts))]
    public void Throws_WhenAnEraTextIsBlankOrTooLong(string title, string slug)
    {
        // Act & Assert
        ShouldThrowBeforeAnySql(() => Start(new NewEra(title, slug, StartDate, EndDate), [Class()]));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Throws_WhenTheEndDateIsNotAfterTheStartDate(int days)
    {
        // Act & Assert
        ShouldThrowBeforeAnySql(() => Start(new NewEra("New Era", "new-era", StartDate, StartDate.AddDays(days)), [Class()]));
    }

    [Theory]
    [MemberData(nameof(InvalidClassTexts))]
    public void Throws_WhenAClassTextIsBlankOrTooLong(string title, string slug)
    {
        // Act & Assert
        ShouldThrowBeforeAnySql(() => Start(Era(), [new NewWeightClass(Gender.Male, title, slug, 74.01m, 83m, juniorsOnly: false)]));
    }

    [Theory]
    [InlineData("83", "83")]
    [InlineData("83.01", "83")]
    [InlineData("74.001", "83")]
    [InlineData("74.01", "83.001")]
    public void Throws_WhenTheLimitsAreNotARangeWithTwoDecimals(string lowerLimit, string upperLimit)
    {
        // Arrange
        decimal lower = decimal.Parse(lowerLimit, CultureInfo.InvariantCulture);
        decimal upper = decimal.Parse(upperLimit, CultureInfo.InvariantCulture);

        // Act & Assert
        ShouldThrowBeforeAnySql(() => Start(Era(), [Class(lowerLimit: lower, upperLimit: upper)]));
    }

    [Theory]
    [MemberData(nameof(InvalidReplacedEraTitles))]
    public void Throws_WhenTheNewTitleOfTheReplacedEraIsBlankOrTooLong(string title)
    {
        // Act & Assert
        ShouldThrowBeforeAnySql(() => _migrationBuilder.StartNewEra(Era(), [Class()], title));
    }

    [Fact]
    public void Throws_WhenNoClassIsListed()
    {
        // Act & Assert
        ShouldThrowBeforeAnySql(() => Start(Era(), []));
    }

    [Fact]
    public void Throws_WhenTwoClassesHaveTheSameGenderLimitsAndJuniorsFlag()
    {
        // Act & Assert
        ShouldThrowBeforeAnySql(() => Start(Era(), [Class("a", upperLimit: 83m), Class("b", upperLimit: 83.00m)]));
    }

    [Fact]
    public void Throws_WhenTwoClassesHaveTheSameSlugInAnotherCase()
    {
        // Act & Assert
        ShouldThrowBeforeAnySql(() => Start(Era(), [Class("83-m"), Class("83-M", lowerLimit: 83.01m, upperLimit: 93m)]));
    }

    [Fact]
    public void Accepts_ClassesThatDifferOnlyInGenderOrJuniorsFlagOrOneLimit()
    {
        // Act
        Start(
            Era(),
            [
                Class("a"),
                new NewWeightClass(Gender.Female, "83", "b", 74.01m, 83m, juniorsOnly: false),
                new NewWeightClass(Gender.Male, "83", "c", 74.01m, 83m, juniorsOnly: true),
                Class("d", lowerLimit: 73.01m),
                Class("e", upperLimit: 84m),
            ]);

        // Assert
        _migrationBuilder.Operations.Count.ShouldBe(1);
    }

    private static NewEra Era() => new("New Era", "new-era", StartDate, EndDate);

    private static NewWeightClass Class(string slug = "83-m", decimal lowerLimit = 74.01m, decimal upperLimit = 83m) =>
        new(Gender.Male, "83", slug, lowerLimit, upperLimit, juniorsOnly: false);

    private void Start(NewEra era, IReadOnlyList<NewWeightClass> classes) => _migrationBuilder.StartNewEra(era, classes);

    private void ShouldThrowBeforeAnySql(Action act)
    {
        act.ShouldThrow<ArgumentException>();
        _migrationBuilder.Operations.ShouldBeEmpty();
    }
}
