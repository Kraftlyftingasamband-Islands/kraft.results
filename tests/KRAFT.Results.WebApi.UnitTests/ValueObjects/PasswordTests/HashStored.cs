using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.ValueObjects;

using Shouldly;

namespace KRAFT.Results.WebApi.UnitTests.ValueObjects.PasswordTests;

public sealed class HashStored
{
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void ReturnsEmptyError_WhenValueIsBlank(string value)
    {
        // Act
        Result<Password> result = Password.HashStored(value);

        // Assert
        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("Password.Empty");
    }

    [Theory]
    [InlineData("a")]
    [InlineData("1234567")]
    [InlineData("12345678")]
    public void ReturnsVerifiableHash_WhenValueIsNotBlank(string value)
    {
        // Act
        Result<Password> result = Password.HashStored(value);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        Password password = result.FromResult();
        password.IsHashed.ShouldBeTrue();
        password.Verify(value).ShouldBeTrue();
    }
}
