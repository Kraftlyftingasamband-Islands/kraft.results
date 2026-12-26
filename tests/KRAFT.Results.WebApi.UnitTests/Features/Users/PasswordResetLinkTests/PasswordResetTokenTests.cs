using KRAFT.Results.WebApi.Features.Users;

using Shouldly;

namespace KRAFT.Results.WebApi.UnitTests.Features.Users.PasswordResetLinkTests;

public sealed class PasswordResetTokenTests
{
    [Fact]
    public void GeneratesThirtyTwoRandomBytesAsBase64Url()
    {
        // Act
        PasswordResetToken token = PasswordResetToken.Generate();

        // Assert
        System.Buffers.Text.Base64Url.DecodeFromChars(token.Value).Length.ShouldBe(32);
        token.Value.ShouldNotContain('+');
        token.Value.ShouldNotContain('/');
        token.Value.ShouldNotContain('=');
    }

    [Fact]
    public void GeneratesADifferentTokenEachTime()
    {
        // Act
        PasswordResetToken first = PasswordResetToken.Generate();
        PasswordResetToken second = PasswordResetToken.Generate();

        // Assert
        first.Value.ShouldNotBe(second.Value);
    }

    [Fact]
    public void HashesTheSameTokenToTheSameSha256Value()
    {
        // Arrange
        PasswordResetToken token = PasswordResetToken.Generate();

        // Act
        byte[] hash = PasswordResetToken.HashOf(token.Value);

        // Assert
        hash.ShouldBe(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(token.Value)));
        token.Hash.ShouldBe(hash);
    }
}
