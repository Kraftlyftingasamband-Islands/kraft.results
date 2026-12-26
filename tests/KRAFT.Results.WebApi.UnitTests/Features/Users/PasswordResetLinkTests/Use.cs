using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.UnitTests.Builders;

using Shouldly;

namespace KRAFT.Results.WebApi.UnitTests.Features.Users.PasswordResetLinkTests;

public sealed class Use
{
    private static readonly DateTime CreatedOn = new(2026, 12, 26, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void ExpiresTwentyFourHoursAfterCreation()
    {
        // Act
        PasswordResetLink link = NewLink();

        // Assert
        link.ExpiresOn.ShouldBe(CreatedOn.AddHours(24));
    }

    [Fact]
    public void MarksTheLinkUsed_JustBeforeItExpires()
    {
        // Arrange
        PasswordResetLink link = NewLink();
        DateTime now = CreatedOn.AddHours(24).AddSeconds(-1);

        // Act
        Result result = link.Use(now);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        link.UsedOn.ShouldBe(now);
    }

    [Fact]
    public void ReturnsDeadLink_WhenExpired()
    {
        // Arrange
        PasswordResetLink link = NewLink();

        // Act
        Result result = link.Use(CreatedOn.AddHours(24));

        // Assert
        result.Error.Code.ShouldBe("Users.PasswordResetLinkDead");
        link.UsedOn.ShouldBeNull();
    }

    [Fact]
    public void ReturnsDeadLink_WhenAlreadyUsed()
    {
        // Arrange
        PasswordResetLink link = NewLink();
        DateTime firstUse = CreatedOn.AddHours(1);
        link.Use(firstUse);

        // Act
        Result result = link.Use(CreatedOn.AddHours(2));

        // Assert
        result.Error.Code.ShouldBe("Users.PasswordResetLinkDead");
        link.UsedOn.ShouldBe(firstUse);
    }

    private static PasswordResetLink NewLink() =>
        PasswordResetLink.Create(new UserBuilder().Build(), PasswordResetToken.Generate(), CreatedOn);
}
