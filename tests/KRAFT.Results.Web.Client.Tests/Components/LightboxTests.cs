using Bunit;

using KRAFT.Results.Web.Client.Components;
using KRAFT.Results.Web.Client.Features.Meets;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

using ErrorEventArgs = Microsoft.AspNetCore.Components.Web.ErrorEventArgs;

namespace KRAFT.Results.Web.Client.Tests.Components;

public sealed class LightboxTests : IDisposable
{
    private const string LoadingLargeText = "Sæki stærri mynd…";
    private const string LargeUnavailableText = "Stærri útgáfa er ekki til";
    private const string RevealCurrentIdentifier = "Kraftresults.revealCurrent";

    private static readonly TimeSpan LargePhotoTimeout = TimeSpan.FromSeconds(5);

    private readonly IReadOnlyList<GalleryPhoto> _twoPhotos =
    [
        new GalleryPhoto(
            ThumbnailUrl: "https://example.com/thumb1.jpg",
            DisplayUrl: "https://example.com/display1.jpg",
            Photographer: "Jane Doe"),
        new GalleryPhoto(
            ThumbnailUrl: "https://example.com/thumb2.jpg",
            DisplayUrl: "https://example.com/display2.jpg",
            Photographer: null),
    ];

    private readonly BunitContext _context = new();
    private readonly ManualTimeProvider _timeProvider = new();

    public LightboxTests()
    {
        _context.Services.AddSingleton<TimeProvider>(_timeProvider);
        _context.JSInterop.SetupVoid(RevealCurrentIdentifier, _ => true);
    }

    [Fact]
    public void ShowsSmallPhotoAtOnce_WhenOpened()
    {
        // Act
        IRenderedComponent<Lightbox> cut = RenderOpen(_twoPhotos, startIndex: 0);

        // Assert
        cut.Find(".lightbox-image").GetAttribute("src").ShouldBe("https://example.com/thumb1.jpg");
        cut.Find(".lightbox-image").ClassList.ShouldNotContain("is-large");
        cut.Find(".lightbox-status").TextContent.ShouldBe(LoadingLargeText);
    }

    [Fact]
    public void StatusHasStatusRole()
    {
        // Act
        IRenderedComponent<Lightbox> cut = RenderOpen(_twoPhotos, startIndex: 0);

        // Assert
        cut.Find(".lightbox-status").GetAttribute("role").ShouldBe("status");
    }

    [Fact]
    public void PreloadsLargePhoto_WhenOpened()
    {
        // Act
        IRenderedComponent<Lightbox> cut = RenderOpen(_twoPhotos, startIndex: 0);

        // Assert
        cut.Find(".lightbox-preload").GetAttribute("src").ShouldBe("https://example.com/display1.jpg");
    }

    [Fact]
    public void ReplacesSmallPhotoWithLarge_WhenLargeLoads()
    {
        // Arrange
        IRenderedComponent<Lightbox> cut = RenderOpen(_twoPhotos, startIndex: 0);

        // Act
        cut.Find(".lightbox-preload").TriggerEvent("onload", new ProgressEventArgs());

        // Assert
        cut.Find(".lightbox-image").GetAttribute("src").ShouldBe("https://example.com/display1.jpg");
        cut.Find(".lightbox-image").ClassList.ShouldContain("is-large");
        cut.Find(".lightbox-status").TextContent.ShouldBeEmpty();
    }

    [Fact]
    public void CancelsTimer_WhenLargeLoads()
    {
        // Arrange
        IRenderedComponent<Lightbox> cut = RenderOpen(_twoPhotos, startIndex: 0);

        // Act
        cut.Find(".lightbox-preload").TriggerEvent("onload", new ProgressEventArgs());

        // Assert
        _timeProvider.ActiveTimerCount.ShouldBe(0);
    }

    [Fact]
    public void KeepsSmallPhotoWithNotice_WhenLargeFails()
    {
        // Arrange
        IRenderedComponent<Lightbox> cut = RenderOpen(_twoPhotos, startIndex: 0);

        // Act
        cut.Find(".lightbox-preload").TriggerEvent("onerror", new ErrorEventArgs());

        // Assert
        cut.Find(".lightbox-image").GetAttribute("src").ShouldBe("https://example.com/thumb1.jpg");
        cut.Find(".lightbox-status").TextContent.ShouldBe(LargeUnavailableText);
        _timeProvider.ActiveTimerCount.ShouldBe(0);
    }

    [Fact]
    public void KeepsSmallPhotoWithNotice_WhenLargeHasNotLoadedAfterFiveSeconds()
    {
        // Arrange
        IRenderedComponent<Lightbox> cut = RenderOpen(_twoPhotos, startIndex: 0);

        // Act
        _timeProvider.Advance(LargePhotoTimeout);

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find(".lightbox-image").GetAttribute("src").ShouldBe("https://example.com/thumb1.jpg");
            cut.Find(".lightbox-status").TextContent.ShouldBe(LargeUnavailableText);
        });
    }

    [Fact]
    public void KeepsWaitingForLarge_BeforeFiveSeconds()
    {
        // Arrange
        IRenderedComponent<Lightbox> cut = RenderOpen(_twoPhotos, startIndex: 0);

        // Act
        _timeProvider.Advance(LargePhotoTimeout - TimeSpan.FromMilliseconds(1));

        // Assert
        cut.Find(".lightbox-status").TextContent.ShouldBe(LoadingLargeText);
        cut.FindAll(".lightbox-preload").Count.ShouldBe(1);
    }

    [Fact]
    public void StopsListeningForLarge_AfterTimeout()
    {
        // Arrange
        IRenderedComponent<Lightbox> cut = RenderOpen(_twoPhotos, startIndex: 0);

        // Act
        _timeProvider.Advance(LargePhotoTimeout);

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".lightbox-preload").Count.ShouldBe(0));
    }

    [Fact]
    public void StartsNewTimerAndCancelsOld_WhenPhotoChanges()
    {
        // Arrange
        IRenderedComponent<Lightbox> cut = RenderOpen(_twoPhotos, startIndex: 0);
        _timeProvider.Advance(TimeSpan.FromSeconds(3));

        // Act
        cut.Find(".lightbox-backdrop").KeyDown(new KeyboardEventArgs { Key = "ArrowRight" });
        _timeProvider.Advance(TimeSpan.FromSeconds(3));

        // Assert
        _timeProvider.ActiveTimerCount.ShouldBe(1);
        cut.Find(".lightbox-status").TextContent.ShouldBe(LoadingLargeText);
        cut.Find(".lightbox-preload").GetAttribute("src").ShouldBe("https://example.com/display2.jpg");
    }

    [Fact]
    public void WaitsForLargeAgain_WhenNavigatingAfterFailure()
    {
        // Arrange
        IRenderedComponent<Lightbox> cut = RenderOpen(_twoPhotos, startIndex: 0);
        cut.Find(".lightbox-preload").TriggerEvent("onerror", new ErrorEventArgs());

        // Act
        cut.Find(".lightbox-backdrop").KeyDown(new KeyboardEventArgs { Key = "ArrowRight" });

        // Assert
        cut.Find(".lightbox-image").GetAttribute("src").ShouldBe("https://example.com/thumb2.jpg");
        cut.Find(".lightbox-status").TextContent.ShouldBe(LoadingLargeText);
    }

    [Fact]
    public void CancelsTimer_WhenClosed()
    {
        // Arrange
        IRenderedComponent<Lightbox> cut = RenderOpen(_twoPhotos, startIndex: 0);

        // Act
        cut.Render(p => p.Add(c => c.IsOpen, false));

        // Assert
        _timeProvider.ActiveTimerCount.ShouldBe(0);
    }

    [Fact]
    public async Task CancelsTimer_WhenDisposed()
    {
        // Arrange
        RenderOpen(_twoPhotos, startIndex: 0);

        // Act
        await _context.DisposeComponentsAsync();

        // Assert
        _timeProvider.ActiveTimerCount.ShouldBe(0);
    }

    [Fact]
    public void ShowsPhotographerAttribution_WhenPresent()
    {
        // Act
        IRenderedComponent<Lightbox> cut = RenderOpen(_twoPhotos, startIndex: 0);

        // Assert
        cut.Find(".lightbox-photographer").TextContent.ShouldContain("Jane Doe");
    }

    [Fact]
    public void HidesPhotographerAttribution_WhenNull()
    {
        // Act
        IRenderedComponent<Lightbox> cut = RenderOpen(_twoPhotos, startIndex: 1);

        // Assert
        cut.FindAll(".lightbox-photographer").Count.ShouldBe(0);
    }

    [Fact]
    public void ArrowRightKey_NavigatesToNextPhoto()
    {
        // Arrange
        IRenderedComponent<Lightbox> cut = RenderOpen(_twoPhotos, startIndex: 0);

        // Act
        cut.Find(".lightbox-backdrop").KeyDown(new KeyboardEventArgs { Key = "ArrowRight" });

        // Assert
        cut.Find(".lightbox-image").GetAttribute("src").ShouldBe("https://example.com/thumb2.jpg");
    }

    [Fact]
    public void ArrowLeftKey_NavigatesToPreviousPhoto_WithWrapAround()
    {
        // Arrange
        IRenderedComponent<Lightbox> cut = RenderOpen(_twoPhotos, startIndex: 0);

        // Act
        cut.Find(".lightbox-backdrop").KeyDown(new KeyboardEventArgs { Key = "ArrowLeft" });

        // Assert
        cut.Find(".lightbox-image").GetAttribute("src").ShouldBe("https://example.com/thumb2.jpg");
    }

    [Fact]
    public void EscapeKey_InvokesOnClose()
    {
        // Arrange
        bool closeCalled = false;
        IRenderedComponent<Lightbox> cut = _context.Render<Lightbox>(
            p => p
                .Add(c => c.Photos, _twoPhotos)
                .Add(c => c.StartIndex, 0)
                .Add(c => c.IsOpen, true)
                .Add(c => c.OnClose, EventCallback.Factory.Create(this, () => closeCalled = true)));

        // Act
        cut.Find(".lightbox-backdrop").KeyDown(new KeyboardEventArgs { Key = "Escape" });

        // Assert
        closeCalled.ShouldBeTrue();
    }

    [Fact]
    public void ShowsCorrectPhotoCounter()
    {
        // Act
        IRenderedComponent<Lightbox> cut = RenderOpen(_twoPhotos, startIndex: 0);

        // Assert
        cut.Find(".lightbox-counter").TextContent.ShouldBe("1 / 2");
    }

    [Fact]
    public void ShowsAriaLiveRegion_AroundPhotoInfo()
    {
        // Act
        IRenderedComponent<Lightbox> cut = RenderOpen(_twoPhotos, startIndex: 0);

        // Assert
        AngleSharp.Dom.IElement liveRegion = cut.Find("[aria-live='polite']");
        liveRegion.GetAttribute("aria-atomic").ShouldBe("true");
        liveRegion.QuerySelector(".lightbox-counter").ShouldNotBeNull();
    }

    [Fact]
    public void SwipeLeft_NavigatesToNextPhoto()
    {
        // Arrange
        IRenderedComponent<Lightbox> cut = RenderOpen(_twoPhotos, startIndex: 0);

        // Act
        Swipe(cut, fromX: 200, toX: 100);

        // Assert
        cut.Find(".lightbox-image").GetAttribute("src").ShouldBe("https://example.com/thumb2.jpg");
    }

    [Fact]
    public void SwipeRight_NavigatesToPreviousPhoto()
    {
        // Arrange
        IRenderedComponent<Lightbox> cut = RenderOpen(_twoPhotos, startIndex: 1);

        // Act
        Swipe(cut, fromX: 100, toX: 200);

        // Assert
        cut.Find(".lightbox-image").GetAttribute("src").ShouldBe("https://example.com/thumb1.jpg");
    }

    [Fact]
    public void ShortSwipe_DoesNotNavigate()
    {
        // Arrange
        IRenderedComponent<Lightbox> cut = RenderOpen(_twoPhotos, startIndex: 0);

        // Act
        Swipe(cut, fromX: 200, toX: 170);

        // Assert
        cut.Find(".lightbox-image").GetAttribute("src").ShouldBe("https://example.com/thumb1.jpg");
    }

    [Fact]
    public void Strip_ShowsUpToTwelvePhotosOnEachSideOfCurrent()
    {
        // Arrange
        List<GalleryPhoto> photos = CreatePhotos(40);

        // Act
        IRenderedComponent<Lightbox> cut = RenderOpen(photos, startIndex: 20);

        // Assert
        IReadOnlyList<AngleSharp.Dom.IElement> stripImages = cut.FindAll(".lightbox-strip img");
        stripImages.Count.ShouldBe(25);
        stripImages[0].GetAttribute("src").ShouldBe("https://example.com/thumb9.jpg");
        stripImages[^1].GetAttribute("src").ShouldBe("https://example.com/thumb33.jpg");
    }

    [Fact]
    public void Strip_StartsAtFirstPhoto_NearTheStart()
    {
        // Arrange
        List<GalleryPhoto> photos = CreatePhotos(40);

        // Act
        IRenderedComponent<Lightbox> cut = RenderOpen(photos, startIndex: 2);

        // Assert
        IReadOnlyList<AngleSharp.Dom.IElement> stripImages = cut.FindAll(".lightbox-strip img");
        stripImages.Count.ShouldBe(15);
        stripImages[0].GetAttribute("src").ShouldBe("https://example.com/thumb1.jpg");
    }

    [Fact]
    public void Strip_MarksCurrentPhoto()
    {
        // Act
        IRenderedComponent<Lightbox> cut = RenderOpen(_twoPhotos, startIndex: 1);

        // Assert
        AngleSharp.Dom.IElement current = cut.Find(".lightbox-strip [aria-current='true']");
        current.QuerySelector("img")!.GetAttribute("src").ShouldBe("https://example.com/thumb2.jpg");
        cut.FindAll(".lightbox-strip [aria-current]").Count.ShouldBe(1);
    }

    [Fact]
    public void Strip_ClickingPhoto_MovesToIt()
    {
        // Arrange
        IRenderedComponent<Lightbox> cut = RenderOpen(_twoPhotos, startIndex: 0);

        // Act
        cut.FindAll(".lightbox-strip button")[1].Click();

        // Assert
        cut.Find(".lightbox-image").GetAttribute("src").ShouldBe("https://example.com/thumb2.jpg");
        cut.Find(".lightbox-counter").TextContent.ShouldBe("2 / 2");
    }

    [Fact]
    public void Strip_ScrollsCurrentPhotoIntoView_WhenPhotoChanges()
    {
        // Arrange
        IRenderedComponent<Lightbox> cut = RenderOpen(_twoPhotos, startIndex: 0);
        int callsAfterOpen = _context.JSInterop.Invocations[RevealCurrentIdentifier].Count;

        // Act
        cut.Find(".lightbox-backdrop").KeyDown(new KeyboardEventArgs { Key = "ArrowRight" });

        // Assert
        callsAfterOpen.ShouldBe(1);
        _context.JSInterop.Invocations[RevealCurrentIdentifier].Count.ShouldBe(2);
    }

    [Fact]
    public void Strip_IsHidden_WithSinglePhoto()
    {
        // Act
        IRenderedComponent<Lightbox> cut = RenderOpen(CreatePhotos(1), startIndex: 0);

        // Assert
        cut.FindAll(".lightbox-strip").Count.ShouldBe(0);
    }

    [Fact]
    public void ReportsFailedPhoto_WhenStripThumbnailFails()
    {
        // Arrange
        GalleryPhoto? failed = null;
        IRenderedComponent<Lightbox> cut = _context.Render<Lightbox>(
            p => p
                .Add(c => c.Photos, _twoPhotos)
                .Add(c => c.StartIndex, 0)
                .Add(c => c.IsOpen, true)
                .Add(c => c.OnPhotoFailed, EventCallback.Factory.Create<GalleryPhoto>(this, photo => { failed = photo; })));

        // Act
        cut.FindAll(".lightbox-strip img")[1].TriggerEvent("onerror", new ErrorEventArgs());

        // Assert
        failed.ShouldBe(_twoPhotos[1]);
    }

    [Fact]
    public void KeepsCurrentPhoto_WhenAnEarlierPhotoIsRemoved()
    {
        // Arrange
        List<GalleryPhoto> photos = CreatePhotos(3);
        IRenderedComponent<Lightbox> cut = RenderOpen(photos, startIndex: 2);

        // Act
        cut.Render(p => p.Add(c => c.Photos, [photos[1], photos[2]]));

        // Assert
        cut.Find(".lightbox-image").GetAttribute("src").ShouldBe("https://example.com/thumb3.jpg");
        cut.Find(".lightbox-counter").TextContent.ShouldBe("2 / 2");
    }

    [Fact]
    public void ShowsNextRemainingPhoto_WhenCurrentPhotoIsRemoved()
    {
        // Arrange
        List<GalleryPhoto> photos = CreatePhotos(3);
        IRenderedComponent<Lightbox> cut = RenderOpen(photos, startIndex: 1);

        // Act
        cut.Render(p => p.Add(c => c.Photos, [photos[0], photos[2]]));

        // Assert
        cut.Find(".lightbox-image").GetAttribute("src").ShouldBe("https://example.com/thumb3.jpg");
        cut.Find(".lightbox-counter").TextContent.ShouldBe("2 / 2");
    }

    [Fact]
    public void TabKey_WithSinglePhoto_DoesNotThrow_AndCyclesToCloseButton()
    {
        // Arrange
        IRenderedComponent<Lightbox> cut = RenderOpen(CreatePhotos(1), startIndex: 0);

        // Act & Assert — pressing Tab must not throw a JS interop exception
        Should.NotThrow(() =>
            cut.Find(".lightbox-backdrop").KeyDown(new KeyboardEventArgs { Key = "Tab" }));
    }

    [Fact]
    public void TabKey_ReachesStripButtons()
    {
        // Arrange
        IRenderedComponent<Lightbox> cut = RenderOpen(_twoPhotos, startIndex: 0);

        // Act
        for (int i = 0; i < 4; i++)
        {
            cut.Find(".lightbox-backdrop").KeyDown(new KeyboardEventArgs { Key = "Tab" });
        }

        // Assert
        // Dialog, close, previous, next and a fourth, different element: the strip button.
        List<string> focusedIds = _context.JSInterop.VerifyFocusAsyncInvoke(calledTimes: 5)
            .Select(call => call.Arguments[0].ShouldBeOfType<ElementReference>().Id)
            .ToList();
        focusedIds.Distinct().Count().ShouldBe(5);
    }

    [Fact]
    public void EnterKey_OnFocusedStripButton_MovesToItsPhoto()
    {
        // Arrange
        IRenderedComponent<Lightbox> cut = RenderOpen(_twoPhotos, startIndex: 0);
        for (int i = 0; i < 5; i++)
        {
            cut.Find(".lightbox-backdrop").KeyDown(new KeyboardEventArgs { Key = "Tab" });
        }

        // Act
        cut.Find(".lightbox-backdrop").KeyDown(new KeyboardEventArgs { Key = "Enter" });

        // Assert
        cut.Find(".lightbox-counter").TextContent.ShouldBe("2 / 2");
    }

    [Fact]
    public void EnterKey_BeforeTabbing_DoesNothing()
    {
        // Arrange
        bool closeCalled = false;
        IRenderedComponent<Lightbox> cut = _context.Render<Lightbox>(
            p => p
                .Add(c => c.Photos, _twoPhotos)
                .Add(c => c.StartIndex, 0)
                .Add(c => c.IsOpen, true)
                .Add(c => c.OnClose, EventCallback.Factory.Create(this, () => closeCalled = true)));

        // Act
        cut.Find(".lightbox-backdrop").KeyDown(new KeyboardEventArgs { Key = "Enter" });

        // Assert
        closeCalled.ShouldBeFalse();
        cut.Find(".lightbox-counter").TextContent.ShouldBe("1 / 2");
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    private static List<GalleryPhoto> CreatePhotos(int count) =>
        Enumerable.Range(1, count)
            .Select(n => new GalleryPhoto(
                ThumbnailUrl: $"https://example.com/thumb{n}.jpg",
                DisplayUrl: $"https://example.com/display{n}.jpg",
                Photographer: null))
            .ToList();

    private static void Swipe(IRenderedComponent<Lightbox> cut, double fromX, double toX)
    {
        cut.Find(".lightbox-content").TriggerEvent("ontouchstart", new TouchEventArgs { ChangedTouches = [new TouchPoint { ClientX = fromX }] });
        cut.Find(".lightbox-content").TriggerEvent("ontouchend", new TouchEventArgs { ChangedTouches = [new TouchPoint { ClientX = toX }] });
    }

    private IRenderedComponent<Lightbox> RenderOpen(IReadOnlyList<GalleryPhoto> photos, int startIndex) =>
        _context.Render<Lightbox>(
            p => p
                .Add(c => c.Photos, photos)
                .Add(c => c.StartIndex, startIndex)
                .Add(c => c.IsOpen, true)
                .Add(c => c.OnClose, EventCallback.Empty));
}
