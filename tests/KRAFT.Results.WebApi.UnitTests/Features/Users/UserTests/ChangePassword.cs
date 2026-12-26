using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.UnitTests.Builders;
using KRAFT.Results.WebApi.ValueObjects;

using Shouldly;

namespace KRAFT.Results.WebApi.UnitTests.Features.Users.UserTests;

public sealed class ChangePassword
{
    private static readonly DateTime Now = new(2026, 12, 26, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void ReturnsTooShortError_WhenNewPasswordHasSevenCharacters()
    {
        // Arrange
        User user = new UserBuilder().Build();
        user.Password = Password.Hash("current-password").FromResult();

        // Act
        Result result = user.ChangePassword("current-password", "1234567", "1234567", Now);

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
        Result result = user.ChangePassword("short", "new-password", "new-password", Now);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        user.Password.Verify("new-password").ShouldBeTrue();
    }

    [Fact]
    public void RecordsTheTimeOfTheChange_WhenSuccessful()
    {
        // Arrange
        User user = new UserBuilder().Build();
        user.Password = Password.Hash("current-password").FromResult();

        // Act
        user.ChangePassword("current-password", "new-password", "new-password", Now);

        // Assert
        user.PasswordChangedOn.ShouldBe(Now);
    }

    [Fact]
    public void KeepsTheTimeOfTheLastChange_WhenCurrentPasswordIsIncorrect()
    {
        // Arrange
        User user = new UserBuilder().Build();
        user.Password = Password.Hash("current-password").FromResult();

        // Act
        user.ChangePassword("wrong-password", "new-password", "new-password", Now);

        // Assert
        user.PasswordChangedOn.ShouldBeNull();
    }

    [Fact]
    public void CountsAsChangedSinceLogin_WhenChangedInALaterSecond()
    {
        // Arrange
        User user = new UserBuilder().Build();
        user.Password = Password.Hash("current-password").FromResult();
        user.ChangePassword("current-password", "new-password", "new-password", Now);

        // Act
        bool changed = user.PasswordChangedSince(new DateTimeOffset(Now.AddSeconds(-1)));

        // Assert
        changed.ShouldBeTrue();
    }

    [Fact]
    public void DoesNotCountAsChangedSinceLogin_WhenChangedInTheSameSecond()
    {
        // Arrange
        User user = new UserBuilder().Build();
        user.Password = Password.Hash("current-password").FromResult();
        user.ChangePassword("current-password", "new-password", "new-password", Now.AddMilliseconds(900));

        // Act
        bool changed = user.PasswordChangedSince(new DateTimeOffset(Now));

        // Assert
        changed.ShouldBeFalse();
    }

    [Fact]
    public void DoesNotCountAsChangedSinceLogin_WhenNeverChanged()
    {
        // Arrange
        User user = new UserBuilder().Build();

        // Act
        bool changed = user.PasswordChangedSince(new DateTimeOffset(Now));

        // Assert
        changed.ShouldBeFalse();
    }
}
