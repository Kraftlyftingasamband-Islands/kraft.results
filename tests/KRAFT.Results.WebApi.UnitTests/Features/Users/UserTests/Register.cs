using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.UnitTests.Builders;
using KRAFT.Results.WebApi.ValueObjects;

using Shouldly;

namespace KRAFT.Results.WebApi.UnitTests.Features.Users.UserTests;

public sealed class Register
{
    private static readonly Email ValidEmail = Email.Create("sigga@example.com").FromResult();
    private static readonly Password ValidPassword = Password.Hash("long-enough").FromResult();

    [Fact]
    public void MarksUserAsSelfRegistered()
    {
        // Act
        Result<User> result = User.Register("sigga", "Sigríður", "Jónsdóttir", ValidEmail, ValidPassword);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        result.FromResult().IsSelfRegistered.ShouldBeTrue();
    }

    [Fact]
    public void RecordsUserAsItsOwnCreator()
    {
        // Act
        Result<User> result = User.Register("sigga", "Sigríður", "Jónsdóttir", ValidEmail, ValidPassword);

        // Assert
        result.FromResult().CreatedBy.ShouldBe("sigga");
    }

    [Theory]
    [InlineData("", "Sigríður", "Jónsdóttir", "Users.UserNameEmpty")]
    [InlineData("sigga@example.com", "Sigríður", "Jónsdóttir", "Users.UserNameContainsAt")]
    [InlineData("sigga", " ", "Jónsdóttir", "Users.FirstNameEmpty")]
    [InlineData("sigga", "Sigríður", "", "Users.LastNameEmpty")]
    [InlineData("uuuuuuuuuuuuuuuuuuuuuuuuuuuuuuuuuuuuuuuuuuuuuuuuuuu", "Sigríður", "Jónsdóttir", "Users.UserNameTooLong")]
    [InlineData("sigga", "fffffffffffffffffffffffffffffffffffffffffffffffffff", "Jónsdóttir", "Users.FirstNameTooLong")]
    [InlineData("sigga", "Sigríður", "lllllllllllllllllllllllllllllllllllllllllllllllllll", "Users.LastNameTooLong")]
    public void ReturnsError_WhenFieldIsInvalid(string userName, string firstName, string lastName, string expectedCode)
    {
        // Act
        Result<User> result = User.Register(userName, firstName, lastName, ValidEmail, ValidPassword);

        // Assert
        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(expectedCode);
    }

    [Fact]
    public void AcceptsFiftyCharacterUsernameAndNames()
    {
        // Arrange
        string fifty = new('a', 50);

        // Act
        Result<User> result = User.Register(fifty, fifty, fifty, ValidEmail, ValidPassword);

        // Assert
        result.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void LeavesUserNotSelfRegistered_WhenAdminCreatesIt()
    {
        // Arrange
        User admin = new UserBuilder().WithUsername("admin").Build();

        // Act
        Result<User> result = User.Create(admin, "sigga", "Sigríður", "Jónsdóttir", ValidEmail, ValidPassword);

        // Assert
        result.FromResult().IsSelfRegistered.ShouldBeFalse();
        result.FromResult().CreatedBy.ShouldBe("admin");
    }
}
