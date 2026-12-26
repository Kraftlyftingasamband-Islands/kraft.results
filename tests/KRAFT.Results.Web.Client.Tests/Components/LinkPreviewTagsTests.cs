using Bunit;

using KRAFT.Results.Web.Client.Components;

using Microsoft.AspNetCore.Components.Web;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Components;

public sealed class LinkPreviewTagsTests : IDisposable
{
    private readonly BunitContext _context = new();

    public LinkPreviewTagsTests()
    {
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
    }

    [Fact]
    public void WritesDescriptionAndOpenGraphTagsToTheHead()
    {
        // Arrange
        IRenderedComponent<HeadOutlet> head = _context.Render<HeadOutlet>();
        LinkPreview preview = new(
            Title: "Jón Jónsson",
            Description: "Keppandi í kraftlyftingum, Breiðablik.",
            Url: new Uri("https://results.example/athletes/jon-jonsson"),
            Image: new Uri("https://images.example/jon.jpg?width=300&height=200&crop=auto"));

        // Act
        _context.Render<LinkPreviewTags>(p => p.Add(c => c.Preview, preview));

        // Assert
        head.WaitForAssertion(() =>
        {
            head.Find("meta[name='description']").GetAttribute("content").ShouldBe("Keppandi í kraftlyftingum, Breiðablik.");
            Property(head, "og:title").ShouldBe("Jón Jónsson");
            Property(head, "og:description").ShouldBe("Keppandi í kraftlyftingum, Breiðablik.");
            Property(head, "og:type").ShouldBe("website");
            Property(head, "og:url").ShouldBe("https://results.example/athletes/jon-jonsson");
            Property(head, "og:image").ShouldBe("https://images.example/jon.jpg?width=300&height=200&crop=auto");
        });
    }

    [Fact]
    public void WritesNoTags_WhenThereIsNoPreview()
    {
        // Arrange
        IRenderedComponent<HeadOutlet> head = _context.Render<HeadOutlet>();

        // Act
        _context.Render<LinkPreviewTags>(p => p.Add(c => c.Preview, null));

        // Assert
        head.FindAll("meta").Count.ShouldBe(0);
    }

    public void Dispose() => _context.Dispose();

    private static string? Property(IRenderedComponent<HeadOutlet> head, string property) =>
        head.Find($"meta[property='{property}']").GetAttribute("content");
}
