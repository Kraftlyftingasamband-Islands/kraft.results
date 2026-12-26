using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.UnitTests.Builders;
using KRAFT.Results.WebApi.ValueObjects;

using Shouldly;

namespace KRAFT.Results.WebApi.UnitTests.Features.Users.UserTests;

public sealed class ResetPassword
{
    private static readonly DateTime Now = new(2026, 12, 26, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void SetsTheNewPassword_WithoutTheCurrentOne()
    {
        // Arrange
        User user = new UserBuilder().Build();
        user.Password = Password.Hash("forgotten-password").FromResult();

        // Act
        Result result = user.ResetPassword("new-password", "new-password", Now);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        user.Password.Verify("new-password").ShouldBeTrue();
    }

    [Fact]
    public void RecordsTheTimeOfTheChange_WhenSuccessful()
    {
        // Arrange
        User user = new UserBuilder().Build();

        // Act
        user.ResetPassword("new-password", "new-password", Now);

        // Assert
        user.PasswordChangedOn.ShouldBe(Now);
        user.ModifiedOn.ShouldBe(Now);
    }

    [Fact]
    public void RecordsTheUserAsTheModifier_WhenSuccessful()
    {
        // Arrange
        User user = new UserBuilder().WithUsername("sigga").Build();

        // Act
        user.ResetPassword("new-password", "new-password", Now);

        // Assert
        user.ModifiedBy.ShouldBe("sigga");
    }

    [Fact]
    public void ReturnsPasswordsDoNotMatch_WhenConfirmationDiffers()
    {
        // Arrange
        User user = new UserBuilder().Build();

        // Act
        Result result = user.ResetPassword("new-password", "other-password", Now);

        // Assert
        result.Error.Code.ShouldBe("Users.PasswordsDoNotMatch");
        user.PasswordChangedOn.ShouldBeNull();
    }

    [Fact]
    public void ReturnsTooShortError_WhenNewPasswordHasSevenCharacters()
    {
        // Arrange
        User user = new UserBuilder().Build();

        // Act
        Result result = user.ResetPassword("1234567", "1234567", Now);

        // Assert
        result.Error.Code.ShouldBe("Password.TooShort");
        user.PasswordChangedOn.ShouldBeNull();
    }

    [Fact]
    public void ReturnsEmptyError_WhenNewPasswordIsBlank()
    {
        // Arrange
        User user = new UserBuilder().Build();

        // Act
        Result result = user.ResetPassword("   ", "   ", Now);

        // Assert
        result.Error.Code.ShouldBe("Password.Empty");
    }
}
