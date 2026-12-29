using Bunit;

using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.Web.Client.Components;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Components;

public sealed class RackPositionPictureTests : IDisposable
{
    private readonly BunitContext _context = new();

    public void Dispose() => _context.Dispose();

    [Theory]
    [InlineData(SquatRackPosition.Straight, false, false)]
    [InlineData(SquatRackPosition.In, true, true)]
    [InlineData(SquatRackPosition.LeftIn, true, false)]
    [InlineData(SquatRackPosition.RightIn, false, true)]
    public void LeansTheRightUprights(SquatRackPosition position, bool left, bool right)
    {
        // Act
        IRenderedComponent<RackPositionPicture> cut = _context.Render<RackPositionPicture>(p => p.Add(c => c.Position, position));

        // Assert
        cut.Find(".rack-left").GetAttribute("style").ShouldBe(left ? "stroke:var(--rack-in, var(--color-primary))" : null);
        cut.Find(".rack-right").GetAttribute("style").ShouldBe(right ? "stroke:var(--rack-in, var(--color-primary))" : null);
        cut.Find(".rack-left path").GetAttribute("d").ShouldBe(left ? "M32 62 L50 12" : "M32 62 L32 12");
        cut.Find(".rack-right path").GetAttribute("d").ShouldBe(right ? "M88 62 L70 12" : "M88 62 L88 12");
    }

    [Fact]
    public void IsHiddenFromScreenReaders_AndWritesLettersOnlyWhenAsked()
    {
        // Act
        IRenderedComponent<RackPositionPicture> plain = _context.Render<RackPositionPicture>(p => p.Add(c => c.Position, SquatRackPosition.In));
        IRenderedComponent<RackPositionPicture> sided = _context.Render<RackPositionPicture>(p => p
            .Add(c => c.Position, SquatRackPosition.In)
            .Add(c => c.ShowSides, true));

        // Assert
        plain.Find("svg").GetAttribute("aria-hidden").ShouldBe("true");
        plain.FindAll("text").ShouldBeEmpty();
        sided.FindAll("text").Select(t => t.TextContent).ShouldBe(["V", "H"]);
    }
}
