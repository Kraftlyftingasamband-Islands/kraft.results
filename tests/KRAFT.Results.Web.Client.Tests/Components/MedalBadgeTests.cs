using Bunit;

using KRAFT.Results.Web.Client.Components;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Components;

public sealed class MedalBadgeTests : IDisposable
{
    private readonly BunitContext _context = new();

    [Theory]
    [InlineData(1, "medal-badge--gold")]
    [InlineData(2, "medal-badge--silver")]
    [InlineData(3, "medal-badge--bronze")]
    public void RendersColouredBadge_ForTopThreeRanks(int rank, string expectedClass)
    {
        // Arrange & Act
        IRenderedComponent<MedalBadge> cut = _context.Render<MedalBadge>(p => p.Add(c => c.Rank, rank));

        // Assert
        AngleSharp.Dom.IElement badge = cut.Find("span.medal-badge");
        badge.ClassList.ShouldContain(expectedClass);
        badge.TextContent.ShouldBe(rank.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public void RendersNothing_ForRankFour()
    {
        // Arrange & Act
        IRenderedComponent<MedalBadge> cut = _context.Render<MedalBadge>(p => p.Add(c => c.Rank, 4));

        // Assert
        cut.Markup.Trim().ShouldBeEmpty();
    }

    public void Dispose() => _context.Dispose();
}
