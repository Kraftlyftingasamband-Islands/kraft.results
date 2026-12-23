using AngleSharp.Dom;

using Bunit;

using KRAFT.Results.Web.Client.Components;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Components;

public sealed class RefereeLightsTests : IDisposable
{
    private readonly BunitContext _context = new();

    [Fact]
    public void IsHiddenFromScreenReaders()
    {
        // Arrange & Act
        IRenderedComponent<RefereeLights> cut = _context.Render<RefereeLights>(
            p => p.Add(c => c.Left, RefereeLight.Red)
                  .Add(c => c.Centre, RefereeLight.Red)
                  .Add(c => c.Right, RefereeLight.Red));

        // Assert
        cut.Find(".referee-lights").GetAttribute("aria-hidden").ShouldBe("true");
    }

    [Fact]
    public void ShowsEachLightInItsState_LeftToRight()
    {
        // Arrange & Act
        IRenderedComponent<RefereeLights> cut = _context.Render<RefereeLights>(
            p => p.Add(c => c.Left, RefereeLight.Red)
                  .Add(c => c.Centre, RefereeLight.White)
                  .Add(c => c.Right, RefereeLight.Off));

        // Assert
        IReadOnlyList<IElement> lights = cut.FindAll(".referee-light");
        lights.Select(l => l.ClassName).ShouldBe(
        [
            "referee-light referee-light--red",
            "referee-light referee-light--white",
            "referee-light referee-light--off",
        ]);
    }

    [Fact]
    public void AllLightsAreOff_ByDefault()
    {
        // Arrange & Act
        IRenderedComponent<RefereeLights> cut = _context.Render<RefereeLights>();

        // Assert
        cut.FindAll(".referee-light--off").Count.ShouldBe(3);
    }

    [Fact]
    public void UsesCompactSize_WhenSmall()
    {
        // Arrange & Act
        IRenderedComponent<RefereeLights> cut = _context.Render<RefereeLights>(
            p => p.Add(c => c.Size, RefereeLightsSize.Small));

        // Assert
        cut.Find(".referee-lights").ClassList.ShouldContain("referee-lights--small");
    }

    public void Dispose()
    {
        _context.Dispose();
    }
}
