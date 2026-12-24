using KRAFT.Results.Contracts;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.ValueObjects;

using Shouldly;

namespace KRAFT.Results.WebApi.UnitTests.ValueObjects.KennitalaTests;

public sealed class Create
{
    [Theory]
    [InlineData("1503942389")]
    [InlineData("150394-2389")]
    [InlineData("  150394-2389 ")]
    public void StoresTenDigits_WhenTypedWithOrWithoutHyphen(string input)
    {
        // Act
        Kennitala kennitala = Kennitala.Create(input).FromResult();

        // Assert
        kennitala.Value.ShouldBe("1503942389");
    }

    [Fact]
    public void FormatsWithHyphenAfterSixDigits()
    {
        // Act
        Kennitala kennitala = Kennitala.Create("1503942389").FromResult();

        // Assert
        kennitala.Formatted.ShouldBe("150394-2389");
    }

    [Theory]
    [InlineData("1503942389", 1994, 3, 15)]
    [InlineData("0101052010", 2005, 1, 1)]
    [InlineData("3112992988", 1899, 12, 31)]
    [InlineData("2902082380", 2008, 2, 29)]
    public void TakesDateOfBirthFromFirstSixDigitsAndCenturyFromLast(string input, int year, int month, int day)
    {
        // Act
        Kennitala kennitala = Kennitala.Create(input).FromResult();

        // Assert
        kennitala.DateOfBirth.ShouldBe(new DateOnly(year, month, day));
    }

    [Fact]
    public void DoesNotValidateCheckDigit()
    {
        // Act
        Result<Kennitala> result = Kennitala.Create("1503942309");

        // Assert
        result.IsSuccess.ShouldBeTrue();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("150394238")]
    [InlineData("15039423890")]
    [InlineData("150394-238")]
    [InlineData("1503-942389")]
    [InlineData("15039a2389")]
    [InlineData("150394--2389")]
    [InlineData("150394 2389")]
    [InlineData("1503942381")] // last digit gives no century
    [InlineData("1503942387")]
    [InlineData("3202942389")] // no real date
    [InlineData("1513942389")]
    [InlineData("0000942389")]
    [InlineData("2902072389")]
    [InlineData("5503942389")] // a company's day + 40
    public void RefusesInput_ThatIsNoKennitala(string input)
    {
        // Act
        Result<Kennitala> result = Kennitala.Create(input);

        // Assert
        result.Error.Code.ShouldBe(ErrorCodes.KennitalaInvalid);
    }

    [Fact]
    public void RefusesDateOfBirth_InTheFuture()
    {
        // Act
        Result<Kennitala> result = Kennitala.Create("0101982380");

        // Assert
        result.Error.Code.ShouldBe(ErrorCodes.KennitalaInvalid);
    }

    [Fact]
    public void DoesNotRepeatTheValue_InTheError()
    {
        // Act
        Result<Kennitala> result = Kennitala.Create("3202942389");

        // Assert
        result.Error.Description.ShouldNotContain("3202942389");
        result.Error.Description.ShouldNotContain("320294");
    }
}
