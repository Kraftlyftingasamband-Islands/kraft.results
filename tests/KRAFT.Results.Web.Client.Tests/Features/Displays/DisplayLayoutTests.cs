using Bunit;

using KRAFT.Results.Web.Client.Features.Displays;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Displays;

public sealed class DisplayLayoutTests : IDisposable
{
    private readonly BunitContext _context = new();

    public void Dispose() => _context.Dispose();

    [Fact]
    public void RendersOneHiddenInteractiveMarker_AfterFirstRender()
    {
        // Act
        IRenderedComponent<DisplayLayout> cut = _context.Render<DisplayLayout>();

        // Assert
        cut.WaitForAssertion(() => cut.Find("div[data-interactive][hidden]"));
        cut.FindAll("[data-interactive]").Count.ShouldBe(1);
    }
}
