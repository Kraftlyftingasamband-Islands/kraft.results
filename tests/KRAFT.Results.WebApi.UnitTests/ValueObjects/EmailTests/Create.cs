using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.ValueObjects;

using Shouldly;

namespace KRAFT.Results.WebApi.UnitTests.ValueObjects.EmailTests;

public sealed class Create
{
    [Fact]
    public void AcceptsHundredCharacterEmail()
    {
        // Arrange
        string value = $"{new string('e', 88)}@example.com";

        // Act
        Result<Email> result = Email.Create(value);

        // Assert
        result.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void ReturnsTooLong_WhenEmailExceedsHundredCharacters()
    {
        // Arrange
        string value = $"{new string('e', 89)}@example.com";

        // Act
        Result<Email> result = Email.Create(value);

        // Assert
        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("Email.TooLong");
    }

    [Fact]
    public void MeasuresLengthAfterTrimming()
    {
        // Arrange
        string value = $"  {new string('e', 88)}@example.com  ";

        // Act
        Result<Email> result = Email.Create(value);

        // Assert
        result.IsSuccess.ShouldBeTrue();
    }
}
