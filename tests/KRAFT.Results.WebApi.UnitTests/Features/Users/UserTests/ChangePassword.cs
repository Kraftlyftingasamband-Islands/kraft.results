using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.UnitTests.Builders;
using KRAFT.Results.WebApi.ValueObjects;

using Shouldly;

namespace KRAFT.Results.WebApi.UnitTests.Features.Users.UserTests;

public sealed class ChangePassword
{
    [Fact]
    public void ReturnsTooShortError_WhenNewPasswordHasSevenCharacters()
    {
        // Arrange
        User user = new UserBuilder().Build();
        user.Password = Password.Hash("current-password").FromResult();

        // Act
        Result result = user.ChangePassword("current-password", "1234567", "1234567");

        // Assert
        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("Password.TooShort");
    }

    [Fact]
    public void ChangesPassword_WhenStoredPlainTextPasswordHasFewerThanEightCharacters()
    {
        // Arrange
        User user = new UserBuilder().Build();
        user.Password = Password.Parse("short");

        // Act
        Result result = user.ChangePassword("short", "new-password", "new-password");

        // Assert
        result.IsSuccess.ShouldBeTrue();
        user.Password.Verify("new-password").ShouldBeTrue();
    }
}
