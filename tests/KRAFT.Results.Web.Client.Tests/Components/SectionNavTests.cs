using Bunit;

using KRAFT.Results.Web.Client.Components;

using Microsoft.AspNetCore.Components;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Components;

public sealed class SectionNavTests : IDisposable
{
    private readonly BunitContext _context = new();

    [Fact]
    public void WhenTrailingIsProvided_RendersItAfterTheLinks()
    {
        // Arrange
        List<SectionNav.SectionNavLink> links = [new("Ferill", "#ferill")];

        // Act
        IRenderedComponent<SectionNav> cut = _context.Render<SectionNav>(parameters => parameters
            .Add(p => p.Links, links)
            .Add(p => p.Trailing, (RenderFragment)(builder => builder.AddMarkupContent(0, "<button>Switch</button>"))));

        // Assert
        cut.Find(".section-nav-trailing button").TextContent.ShouldBe("Switch");
        cut.Find("nav").LastElementChild.ShouldNotBeNull().ClassList.ShouldContain("section-nav-trailing");
    }

    [Fact]
    public void WhenTrailingIsNotProvided_RendersOnlyLinks()
    {
        // Arrange
        List<SectionNav.SectionNavLink> links = [new("Ferill", "#ferill")];

        // Act
        IRenderedComponent<SectionNav> cut = _context.Render<SectionNav>(parameters => parameters.Add(p => p.Links, links));

        // Assert
        cut.FindAll(".section-nav-trailing").Count.ShouldBe(0);
        cut.FindAll("a.section-nav-link").Count.ShouldBe(1);
    }

    public void Dispose()
    {
        _context.Dispose();
    }
}
