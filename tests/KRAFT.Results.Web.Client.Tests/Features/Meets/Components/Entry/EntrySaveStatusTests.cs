using Bunit;

using KRAFT.Results.Web.Client.Features.Meets.Components.Entry;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Meets.Components.Entry;

public sealed class EntrySaveStatusTests : IDisposable
{
    private readonly BunitContext _context = new();

    [Fact]
    public void ReadsAllSaved_WhenNothingIsPendingOrFailed()
    {
        // Arrange

        // Act
        IRenderedComponent<EntrySaveStatus> cut = _context.Render<EntrySaveStatus>();

        // Assert
        cut.Find("[role='status']").TextContent.Trim().ShouldBe("Allt vistað");
        cut.FindAll(".entry-save-retry").ShouldBeEmpty();
    }

    [Fact]
    public void ReadsSaving_WhileARequestIsOnItsWay_EvenWithUnsavedValues()
    {
        // Arrange

        // Act
        IRenderedComponent<EntrySaveStatus> cut = _context.Render<EntrySaveStatus>(p => p
            .Add(c => c.IsSaving, true)
            .Add(c => c.Unsaved, 3)
            .Add(c => c.CanRetry, true));

        // Assert
        cut.Find("[role='status']").TextContent.Trim().ShouldBe("Vista…");
        cut.FindAll(".entry-save-retry").ShouldBeEmpty();
    }

    [Theory]
    [InlineData(1, "1 óvistuð")]
    [InlineData(2, "2 óvistaðar")]
    [InlineData(11, "11 óvistaðar")]
    [InlineData(21, "21 óvistuð")]
    [InlineData(111, "111 óvistaðar")]
    [InlineData(101, "101 óvistuð")]
    public void CountsUnsavedValuesWithIcelandicNumberAgreement(int unsaved, string expected)
    {
        // Arrange

        // Act
        IRenderedComponent<EntrySaveStatus> cut = _context.Render<EntrySaveStatus>(p => p.Add(c => c.Unsaved, unsaved));

        // Assert
        cut.Find("[role='status']").TextContent.Trim().ShouldBe(expected);
    }

    [Fact]
    public void HidesRetry_WhileAutomaticRetriesRemain()
    {
        // Arrange

        // Act
        IRenderedComponent<EntrySaveStatus> cut = _context.Render<EntrySaveStatus>(p => p.Add(c => c.Unsaved, 1));

        // Assert
        cut.FindAll(".entry-save-retry").ShouldBeEmpty();
    }

    [Fact]
    public void RetriesOnClick_WhenAutomaticRetriesAreUsedUp()
    {
        // Arrange
        int retries = 0;
        IRenderedComponent<EntrySaveStatus> cut = _context.Render<EntrySaveStatus>(p => p
            .Add(c => c.Unsaved, 1)
            .Add(c => c.CanRetry, true)
            .Add(c => c.OnRetry, () => retries++));

        // Act
        cut.Find("button.entry-save-retry").Click();

        // Assert
        cut.Find("button.entry-save-retry").TextContent.ShouldBe("Reyna aftur");
        retries.ShouldBe(1);
    }

    public void Dispose()
    {
        _context.Dispose();
    }
}
