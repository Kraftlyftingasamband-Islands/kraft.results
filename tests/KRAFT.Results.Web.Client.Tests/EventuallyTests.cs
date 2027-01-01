using Shouldly;

namespace KRAFT.Results.Web.Client.Tests;

public sealed class EventuallyTests
{
    [Fact]
    public void Assert_TriesAgain_AfterAnInvalidOperationException()
    {
        // Arrange
        int tries = 0;

        // Act
        Eventually.Assert(() => ThrowOnFirstTry(ref tries, new InvalidOperationException()));

        // Assert
        tries.ShouldBe(2);
    }

    [Fact]
    public void Assert_TriesAgain_AfterAShouldAssertException()
    {
        // Arrange
        int tries = 0;

        // Act
        Eventually.Assert(() => ThrowOnFirstTry(ref tries, new ShouldAssertException("Not yet.")));

        // Assert
        tries.ShouldBe(2);
    }

    [Fact]
    public async Task AssertAsync_TriesAgain_AfterAnInvalidOperationException()
    {
        // Arrange
        int tries = 0;

        // Act
        await Eventually.AssertAsync(() => ThrowOnFirstTry(ref tries, new InvalidOperationException()));

        // Assert
        tries.ShouldBe(2);
    }

    [Fact]
    public async Task AssertAsync_TriesAgain_AfterAShouldAssertException()
    {
        // Arrange
        int tries = 0;

        // Act
        await Eventually.AssertAsync(() => ThrowOnFirstTry(ref tries, new ShouldAssertException("Not yet.")));

        // Assert
        tries.ShouldBe(2);
    }

    [Fact]
    public void Assert_ThrowsTheAssertionsOwnException_WhenItNeverPasses()
    {
        // Arrange
        int tries = 0;

        // Act
        InvalidOperationException thrown = Should.Throw<InvalidOperationException>(
            () => Eventually.Assert(() => throw new InvalidOperationException($"Try {++tries}")));

        // Assert
        thrown.Message.ShouldBe($"Try {tries}");
    }

    [Fact]
    public async Task AssertAsync_ThrowsTheAssertionsOwnException_WhenItNeverPasses()
    {
        // Arrange
        int tries = 0;

        // Act
        InvalidOperationException thrown = await Should.ThrowAsync<InvalidOperationException>(
            () => Eventually.AssertAsync(() => throw new InvalidOperationException($"Try {++tries}")));

        // Assert
        thrown.Message.ShouldBe($"Try {tries}");
    }

    private static void ThrowOnFirstTry(ref int tries, Exception exception)
    {
        if (++tries == 1)
        {
            throw exception;
        }
    }
}
