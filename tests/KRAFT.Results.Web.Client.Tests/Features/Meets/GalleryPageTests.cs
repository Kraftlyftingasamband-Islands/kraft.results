using System.Net;
using System.Net.Http.Json;

using Bunit;
using Bunit.TestDoubles;

using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Web.Client.Features.Meets;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Meets;

public sealed class GalleryPageTests : IDisposable
{
    private const string ImageBaseUrl = "https://example.blob.core.windows.net/images";
    private const string MeetTitle = "Íslandsmeistaramót 2004";
    private const string MeetLocation = "Laugardalshöll";

    private static readonly DateOnly MeetStartDate = new(2004, 4, 24);

    private readonly BunitContext _context = new();

    public GalleryPageTests()
    {
        _context.Services.AddSingleton(TimeProvider.System);
        _context.JSInterop.SetupVoid("Kraftresults.revealCurrent", _ => true);
    }

    [Fact]
    public void RendersThumbnailGrid_WhenPhotosExist()
    {
        // Arrange
        List<PhotoSummary> photos =
        [
            new(ImageFilename: "photo1.jpg", Photographer: null),
            new(ImageFilename: "photo2.jpg", Photographer: "Jane Doe"),
        ];
        RegisterHttpClient(photos);

        // Act
        IRenderedComponent<GalleryPage> cut = _context.Render<GalleryPage>(
            p => p.Add(c => c.Slug, "test-meet"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find(".gallery-sheet").ShouldNotBeNull();
            cut.FindAll(".gallery-thumb").Count.ShouldBe(2);
        });
    }

    [Fact]
    public void ShowsEmptyState_WhenNoPhotos()
    {
        // Arrange
        RegisterHttpClient([]);

        // Act
        IRenderedComponent<GalleryPage> cut = _context.Render<GalleryPage>(
            p => p.Add(c => c.Slug, "test-meet"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find(".empty-state").TextContent.ShouldContain("Engar myndir fundust.");
        });
    }

    [Fact]
    public void ThumbnailSrcs_ContainThumbnailQueryString()
    {
        // Arrange
        List<PhotoSummary> photos =
        [
            new(ImageFilename: "myphoto.jpg", Photographer: null),
        ];
        RegisterHttpClient(photos);

        // Act
        IRenderedComponent<GalleryPage> cut = _context.Render<GalleryPage>(
            p => p.Add(c => c.Slug, "test-meet"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            AngleSharp.Dom.IElement img = cut.Find(".gallery-thumb img");
            img.GetAttribute("src").ShouldBe($"{ImageBaseUrl}/myphoto.jpg{MeetPhotoSizes.Thumbnail}");
        });
    }

    [Theory]
    [InlineData("../traversal.jpg")]
    [InlineData("//cdn.evil.com/img.jpg")]
    [InlineData("has/slash.jpg")]
    [InlineData("has\\backslash.jpg")]
    [InlineData("has:colon.jpg")]
    [InlineData("has?query.jpg")]
    [InlineData("has#hash.jpg")]
    public void SkipsPhotos_WithInvalidFilenames(string invalidFilename)
    {
        // Arrange
        List<PhotoSummary> photos =
        [
            new(ImageFilename: "valid.jpg", Photographer: null),
            new(ImageFilename: invalidFilename, Photographer: null),
        ];
        RegisterHttpClient(photos);

        // Act
        IRenderedComponent<GalleryPage> cut = _context.Render<GalleryPage>(
            p => p.Add(c => c.Slug, "test-meet"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.FindAll(".gallery-thumb").Count.ShouldBe(1);
        });
    }

    [Fact]
    public void ClosingLightbox_ReturnsFocusToThumbnail_WhenPhotosWereKept()
    {
        // Arrange
        List<PhotoSummary> photos =
        [
            new(ImageFilename: "first.jpg", Photographer: null),
            new(ImageFilename: "second.jpg", Photographer: null),
        ];
        RegisterHttpClient(photos);
        BunitPersistentComponentState state = _context.AddPersistentState();
        IRenderedComponent<GalleryPage> prerendered = _context.Render<GalleryPage>(
            p => p.Add(c => c.Slug, "test-meet"));
        prerendered.WaitForAssertion(() => prerendered.FindAll(".gallery-thumb").Count.ShouldBe(2));
        state.TriggerOnPersisting();
        IRenderedComponent<GalleryPage> cut = _context.Render<GalleryPage>(
            p => p.Add(c => c.Slug, "test-meet"));
        cut.FindAll(".gallery-thumb")[1].Click();

        // Act
        cut.Find(".lightbox-close").Click();

        // Assert
        IReadOnlyList<JSRuntimeInvocation> focusCalls = _context.JSInterop.VerifyFocusAsyncInvoke(calledTimes: 2);
        ElementReference backdrop = focusCalls[0].Arguments[0].ShouldBeOfType<ElementReference>();
        ElementReference thumbnail = focusCalls[1].Arguments[0].ShouldBeOfType<ElementReference>();
        thumbnail.Id.ShouldNotBeNullOrEmpty();
        thumbnail.Id.ShouldNotBe(backdrop.Id);
    }

    [Fact]
    public void Header_ShowsTitleDatePlaceAndPhotoCount()
    {
        // Arrange
        RegisterHttpClient(CreatePhotos(3));

        // Act
        IRenderedComponent<GalleryPage> cut = _context.Render<GalleryPage>(
            p => p.Add(c => c.Slug, "test-meet"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find(".gallery-sheet h1").TextContent.ShouldBe(MeetTitle);
            cut.Find(".gallery-meta").TextContent.ShouldBe("24.04.2004 · Laugardalshöll · 3 myndir");
        });
    }

    [Fact]
    public void Header_LeavesOutPlace_WhenLocationIsNull()
    {
        // Arrange
        RegisterHttpClient(CreatePhotos(2), location: null);

        // Act
        IRenderedComponent<GalleryPage> cut = _context.Render<GalleryPage>(
            p => p.Add(c => c.Slug, "test-meet"));

        // Assert
        cut.WaitForAssertion(() => cut.Find(".gallery-meta").TextContent.ShouldBe("24.04.2004 · 2 myndir"));
    }

    [Fact]
    public void Header_ListsDistinctPhotographers_InOrderOfFirstAppearance()
    {
        // Arrange
        List<PhotoSummary> photos =
        [
            new(ImageFilename: "a.jpg", Photographer: "Jón"),
            new(ImageFilename: "b.jpg", Photographer: null),
            new(ImageFilename: "c.jpg", Photographer: "Anna"),
            new(ImageFilename: "d.jpg", Photographer: "Jón"),
            new(ImageFilename: "e.jpg", Photographer: " "),
        ];
        RegisterHttpClient(photos);

        // Act
        IRenderedComponent<GalleryPage> cut = _context.Render<GalleryPage>(
            p => p.Add(c => c.Slug, "test-meet"));

        // Assert
        cut.WaitForAssertion(() =>
            cut.Find(".gallery-meta").TextContent.ShouldBe("24.04.2004 · Laugardalshöll · 5 myndir · Myndir: Jón, Anna"));
    }

    [Fact]
    public void Header_LinksToTheMeet()
    {
        // Arrange
        RegisterHttpClient(CreatePhotos(1));

        // Act
        IRenderedComponent<GalleryPage> cut = _context.Render<GalleryPage>(
            p => p.Add(c => c.Slug, "test-meet"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            AngleSharp.Dom.IElement link = cut.Find(".gallery-meet-link");
            link.TextContent.ShouldBe("Sjá mótið");
            link.GetAttribute("href").ShouldBe("/meets/test-meet");
        });
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(7, true)]
    [InlineData(8, false)]
    public void Sheet_FitsItsContent_WithFewerThanEightPhotos(int photoCount, bool fitsContent)
    {
        // Arrange
        RegisterHttpClient(CreatePhotos(photoCount));

        // Act
        IRenderedComponent<GalleryPage> cut = _context.Render<GalleryPage>(
            p => p.Add(c => c.Slug, "test-meet"));

        // Assert
        cut.WaitForAssertion(() =>
            cut.Find(".gallery-sheet").ClassList.Contains("gallery-sheet--few").ShouldBe(fitsContent));
    }

    [Fact]
    public void FailedThumbnail_IsRemovedFromSheet_AndCountsUseRemainingPhotos()
    {
        // Arrange
        RegisterHttpClient(CreatePhotos(3));
        IRenderedComponent<GalleryPage> cut = _context.Render<GalleryPage>(
            p => p.Add(c => c.Slug, "test-meet"));
        cut.WaitForAssertion(() => cut.FindAll(".gallery-thumb").Count.ShouldBe(3));

        // Act
        cut.FindAll(".gallery-thumb img")[0].TriggerEvent("onerror", new Microsoft.AspNetCore.Components.Web.ErrorEventArgs());

        // Assert
        IReadOnlyList<AngleSharp.Dom.IElement> thumbs = cut.FindAll(".gallery-thumb");
        thumbs.Count.ShouldBe(2);
        thumbs[0].QuerySelector("img")!.GetAttribute("src").ShouldBe($"{ImageBaseUrl}/photo2.jpg{MeetPhotoSizes.Thumbnail}");
        thumbs[0].GetAttribute("aria-label").ShouldBe("Opna mynd 1 af 2");
        cut.Find(".gallery-meta").TextContent.ShouldContain("2 myndir");
    }

    [Fact]
    public void FailedThumbnail_IsLeftOutOfTheViewer()
    {
        // Arrange
        RegisterHttpClient(CreatePhotos(3));
        IRenderedComponent<GalleryPage> cut = _context.Render<GalleryPage>(
            p => p.Add(c => c.Slug, "test-meet"));
        cut.WaitForAssertion(() => cut.FindAll(".gallery-thumb").Count.ShouldBe(3));
        cut.FindAll(".gallery-thumb img")[1].TriggerEvent("onerror", new Microsoft.AspNetCore.Components.Web.ErrorEventArgs());

        // Act
        cut.FindAll(".gallery-thumb")[0].Click();

        // Assert
        cut.Find(".lightbox-counter").TextContent.ShouldBe("1 / 2");
        cut.FindAll(".lightbox-strip img").Count.ShouldBe(2);
    }

    [Fact]
    public void FailedPhotoInViewer_IsRemovedFromSheet()
    {
        // Arrange
        RegisterHttpClient(CreatePhotos(3));
        IRenderedComponent<GalleryPage> cut = _context.Render<GalleryPage>(
            p => p.Add(c => c.Slug, "test-meet"));
        cut.WaitForAssertion(() => cut.FindAll(".gallery-thumb").Count.ShouldBe(3));
        cut.FindAll(".gallery-thumb")[0].Click();

        // Act
        cut.FindAll(".lightbox-strip img")[2].TriggerEvent("onerror", new Microsoft.AspNetCore.Components.Web.ErrorEventArgs());

        // Assert
        cut.FindAll(".gallery-thumb").Count.ShouldBe(2);
        cut.Find(".lightbox-counter").TextContent.ShouldBe("1 / 2");
    }

    [Fact]
    public void ShowsEmptyState_WhenEveryThumbnailFails()
    {
        // Arrange
        RegisterHttpClient(CreatePhotos(2));
        IRenderedComponent<GalleryPage> cut = _context.Render<GalleryPage>(
            p => p.Add(c => c.Slug, "test-meet"));
        cut.WaitForAssertion(() => cut.FindAll(".gallery-thumb").Count.ShouldBe(2));

        // Act
        cut.FindAll(".gallery-thumb img")[0].TriggerEvent("onerror", new Microsoft.AspNetCore.Components.Web.ErrorEventArgs());
        cut.FindAll(".gallery-thumb img")[0].TriggerEvent("onerror", new Microsoft.AspNetCore.Components.Web.ErrorEventArgs());

        // Assert
        cut.FindAll(".gallery-thumb").Count.ShouldBe(0);
        cut.Find(".gallery-sheet .empty-state").TextContent.ShouldBe("Engar myndir fundust.");
    }

    [Fact]
    public void SetsBrowserTabTitle()
    {
        // Arrange
        RegisterHttpClient(CreatePhotos(1));

        // Act
        IRenderedComponent<GalleryPage> cut = _context.Render<GalleryPage>(
            p => p.Add(c => c.Slug, "test-meet"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            RenderFragment title = cut.FindComponent<Microsoft.AspNetCore.Components.Web.PageTitle>().Instance.ChildContent!;
            WebUtility.HtmlDecode(_context.Render(title).Markup).ShouldBe($"{MeetTitle} — Myndir");
        });
    }

    [Fact]
    public void ShowsNotFoundMessage_WhenTheApiAnswers404()
    {
        // Arrange
        RegisterNotFoundHttpClient();
        RegisterConfiguration();

        // Act
        IRenderedComponent<GalleryPage> cut = _context.Render<GalleryPage>(p => p.Add(c => c.Slug, "nonexistent"));

        // Assert
        cut.WaitForAssertion(() => cut.Find("[role='alert']").TextContent.Trim().ShouldBe("Mót fannst ekki."));
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    private static List<PhotoSummary> CreatePhotos(int count) =>
        Enumerable.Range(1, count)
            .Select(n => new PhotoSummary(ImageFilename: $"photo{n}.jpg", Photographer: null))
            .ToList();

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void RegisterNotFoundHttpClient() =>
        _context.Services.AddSingleton(new HttpClient(new NotFoundHttpMessageHandler()) { BaseAddress = new Uri("http://localhost") });

    private void RegisterHttpClient(List<PhotoSummary> photos, string? location = MeetLocation)
    {
        RegisterHttpClient(new MeetPhotos(MeetTitle, MeetStartDate, location, photos));
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void RegisterHttpClient(MeetPhotos response)
    {
        GalleryPageMockHandler handler = new(response);
        HttpClient httpClient = new(handler) { BaseAddress = new Uri("http://localhost") };
        _context.Services.AddSingleton(httpClient);
        RegisterConfiguration();
        _context.AddAuthorization();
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

    private sealed class GalleryPageMockHandler(MeetPhotos response) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            request.RequestUri!.AbsolutePath.ShouldBe("/meets/test-meet/photos");
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(response),
            });
        }
    }
}
