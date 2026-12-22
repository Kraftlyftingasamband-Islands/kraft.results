using Bunit;

using KRAFT.Results.Web.Client.Components;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Components;

public sealed class AthletePhotoTests : IDisposable
{
    private const string ImageBaseUrl = "https://example.blob.core.windows.net/images";

    private readonly BunitContext _context = new();

    public AthletePhotoTests()
    {
        RegisterConfiguration();
    }

    [Fact]
    public void RendersSvgPlaceholder_WhenFilenameIsNull()
    {
        // Arrange

        // Act
        IRenderedComponent<AthletePhoto> cut = _context.Render<AthletePhoto>(
            p => p
                .Add(c => c.Alt, "test")
                .Add(c => c.Size, AthletePhotoSize.Small));

        // Assert
        cut.Find(".athlete-photo svg").ShouldNotBeNull();
        cut.FindAll(".athlete-photo img").Count.ShouldBe(0);
    }

    [Fact]
    public void RendersSvgPlaceholder_WhenFilenameIsEmpty()
    {
        // Arrange

        // Act
        IRenderedComponent<AthletePhoto> cut = _context.Render<AthletePhoto>(
            p => p
                .Add(c => c.Filename, string.Empty)
                .Add(c => c.Alt, "test")
                .Add(c => c.Size, AthletePhotoSize.Small));

        // Assert
        cut.Find(".athlete-photo svg").ShouldNotBeNull();
        cut.FindAll(".athlete-photo img").Count.ShouldBe(0);
    }

    [Fact]
    public void WhenSizeIsSmall_SrcQueryStringIsPinned64x64Crop()
    {
        // Arrange

        // Act
        IRenderedComponent<AthletePhoto> cut = _context.Render<AthletePhoto>(
            p => p
                .Add(c => c.Filename, "jondoe.jpg")
                .Add(c => c.Alt, "test")
                .Add(c => c.Size, AthletePhotoSize.Small));

        // Assert
        AngleSharp.Dom.IElement img = cut.Find(".athlete-photo img");
        img.GetAttribute("src").ShouldBe($"{ImageBaseUrl}/jondoe.jpg?width=64&height=64&crop=auto");
    }

    [Fact]
    public void WhenSizeIsLarge_SrcQueryStringIsPinned300x200Crop()
    {
        // Arrange

        // Act
        IRenderedComponent<AthletePhoto> cut = _context.Render<AthletePhoto>(
            p => p
                .Add(c => c.Filename, "jondoe.jpg")
                .Add(c => c.Alt, "test")
                .Add(c => c.Size, AthletePhotoSize.Large));

        // Assert
        AngleSharp.Dom.IElement img = cut.Find(".athlete-photo img");
        img.GetAttribute("src").ShouldBe($"{ImageBaseUrl}/jondoe.jpg?width=300&height=200&crop=auto");
    }

    [Fact]
    public void RendersAltText_WhenAltIsProvided()
    {
        // Arrange

        // Act
        IRenderedComponent<AthletePhoto> cut = _context.Render<AthletePhoto>(
            p => p
                .Add(c => c.Filename, "jondoe.jpg")
                .Add(c => c.Alt, "Jón Döe")
                .Add(c => c.Size, AthletePhotoSize.Small));

        // Assert
        AngleSharp.Dom.IElement img = cut.Find(".athlete-photo img");
        img.GetAttribute("alt").ShouldBe("Jón Döe");
    }

    [Theory]
    [InlineData(AthletePhotoSize.Small, "athlete-photo--sm")]
    [InlineData(AthletePhotoSize.Large, "athlete-photo--lg")]
    public void AppliesSizeClass_ForEachSize(AthletePhotoSize size, string expectedClass)
    {
        // Arrange

        // Act
        IRenderedComponent<AthletePhoto> cut = _context.Render<AthletePhoto>(
            p => p
                .Add(c => c.Alt, "test")
                .Add(c => c.Size, size));

        // Assert
        cut.Find($".athlete-photo.{expectedClass}").ShouldNotBeNull();
    }

    [Theory]
    [InlineData(AthletePhotoSize.Small)]
    [InlineData(AthletePhotoSize.Large)]
    public void DoesNotEmitSrcset_ForAnySize(AthletePhotoSize size)
    {
        // Arrange

        // Act
        IRenderedComponent<AthletePhoto> cut = _context.Render<AthletePhoto>(
            p => p
                .Add(c => c.Filename, "jondoe.jpg")
                .Add(c => c.Alt, "test")
                .Add(c => c.Size, size));

        // Assert
        AngleSharp.Dom.IElement img = cut.Find(".athlete-photo img");
        img.GetAttribute("srcset").ShouldBeNull();
    }

    [Fact]
    public void ShowsPlaceholder_WhenFilenameContainsComma()
    {
        // Arrange

        // Act
        IRenderedComponent<AthletePhoto> cut = _context.Render<AthletePhoto>(
            p => p
                .Add(c => c.Filename, "evil,photo.jpg")
                .Add(c => c.Alt, "test")
                .Add(c => c.Size, AthletePhotoSize.Small));

        // Assert
        cut.Find(".athlete-photo svg").ShouldNotBeNull();
        cut.FindAll(".athlete-photo img").Count.ShouldBe(0);
    }

    [Fact]
    public void ShowsPlaceholder_WhenFilenameContainsSpace()
    {
        // Arrange

        // Act
        IRenderedComponent<AthletePhoto> cut = _context.Render<AthletePhoto>(
            p => p
                .Add(c => c.Filename, "evil photo.jpg")
                .Add(c => c.Alt, "test")
                .Add(c => c.Size, AthletePhotoSize.Small));

        // Assert
        cut.Find(".athlete-photo svg").ShouldNotBeNull();
        cut.FindAll(".athlete-photo img").Count.ShouldBe(0);
    }

    [Fact]
    public void ShowsPlaceholder_WhenFilenameContainsPercent()
    {
        // Arrange

        // Act
        IRenderedComponent<AthletePhoto> cut = _context.Render<AthletePhoto>(
            p => p
                .Add(c => c.Filename, "logo%2Fevil.png")
                .Add(c => c.Alt, "test")
                .Add(c => c.Size, AthletePhotoSize.Small));

        // Assert
        cut.Find(".athlete-photo svg").ShouldNotBeNull();
        cut.FindAll(".athlete-photo img").Count.ShouldBe(0);
    }

    [Theory]
    [InlineData("../evil.png")]
    [InlineData("subdir/photo.png")]
    [InlineData("C:\\photos\\evil.png")]
    [InlineData("http://evil.com/photo.png")]
    [InlineData("//evil.com/photo.png")]
    [InlineData("javascript:alert(1)")]
    [InlineData("photo.png?width=999")]
    [InlineData("photo.png#section")]
    public void ShowsPlaceholder_WhenFilenameContainsUnsafeCharacters(string invalidFilename)
    {
        // Arrange

        // Act
        IRenderedComponent<AthletePhoto> cut = _context.Render<AthletePhoto>(
            p => p
                .Add(c => c.Filename, invalidFilename)
                .Add(c => c.Alt, "test")
                .Add(c => c.Size, AthletePhotoSize.Small));

        // Assert
        cut.Find(".athlete-photo svg").ShouldNotBeNull();
        cut.FindAll(".athlete-photo img").Count.ShouldBe(0);
    }

    [Fact]
    public void UsesImageBaseUrlFromConfiguration()
    {
        // Arrange

        // Act
        IRenderedComponent<AthletePhoto> cut = _context.Render<AthletePhoto>(
            p => p
                .Add(c => c.Filename, "jondoe.jpg")
                .Add(c => c.Alt, "test")
                .Add(c => c.Size, AthletePhotoSize.Small));

        // Assert
        AngleSharp.Dom.IElement img = cut.Find(".athlete-photo img");
        img.GetAttribute("src").ShouldStartWith(ImageBaseUrl);
    }

    [Fact]
    public void RendersSilhouette_WhenInitialsAreNotRequested()
    {
        // Arrange

        // Act
        IRenderedComponent<AthletePhoto> cut = _context.Render<AthletePhoto>(
            p => p
                .Add(c => c.Alt, "Jón Jónsson")
                .Add(c => c.Size, AthletePhotoSize.Small));

        // Assert
        cut.FindAll(".athlete-photo-initials").ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Kristín Lára Þórhallsdóttir", "KÞ")]
    [InlineData("ásta  björk", "ÁB")]
    [InlineData("Jón", "J")]
    public void RendersInitials_WhenNoPhotoAndInitialsAreRequested(string name, string expected)
    {
        // Arrange

        // Act
        IRenderedComponent<AthletePhoto> cut = _context.Render<AthletePhoto>(
            p => p
                .Add(c => c.Alt, name)
                .Add(c => c.Size, AthletePhotoSize.Small)
                .Add(c => c.ShowInitials, true));

        // Assert
        cut.Find(".athlete-photo-initials").TextContent.ShouldBe(expected);
        cut.FindAll(".athlete-photo svg").ShouldBeEmpty();
    }

    [Fact]
    public void KeepsInitialsHiddenBehindPhoto_UntilThePhotoFailsToLoad()
    {
        // Arrange

        // Act
        IRenderedComponent<AthletePhoto> cut = _context.Render<AthletePhoto>(
            p => p
                .Add(c => c.Filename, "jondoe.jpg")
                .Add(c => c.Alt, "Jón Jónsson")
                .Add(c => c.Size, AthletePhotoSize.Small)
                .Add(c => c.ShowInitials, true));

        // Assert
        cut.Find(".athlete-photo img").GetAttribute("onerror").ShouldNotBeNull();
        cut.Find(".athlete-photo-initials").GetAttribute("style").ShouldBe("display:none");
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    private void RegisterConfiguration()
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ImageBaseUrl"] = ImageBaseUrl,
            })
            .Build();
        _context.Services.AddSingleton(configuration);
    }
}
