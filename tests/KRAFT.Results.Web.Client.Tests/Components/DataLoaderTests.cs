using System.Net;

using Bunit;
using Bunit.TestDoubles;

using KRAFT.Results.Web.Client.Components;

using Microsoft.AspNetCore.Components;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Components;

public sealed class DataLoaderTests : IDisposable
{
    private static readonly RenderFragment<string> ResultContent = data => builder =>
        builder.AddMarkupContent(0, $"<span class='result'>{data}</span>");

    private readonly BunitContext _context = new();

    [Fact]
    public void ShowsLoadingSpinner_WhenDataIsBeingFetched()
    {
        // Arrange
        TaskCompletionSource<string?> tcs = new();
        RenderFragment<string> childContent = _ => builder => { };

        // Act
        IRenderedComponent<DataLoader<string>> cut = _context.Render<DataLoader<string>>(
            p => p.Add(c => c.Loader, () => tcs.Task)
                  .Add(c => c.Noun, "gögn")
                  .Add(c => c.ChildContent, childContent));

        // Assert
        cut.Find("[role='status']").ShouldNotBeNull();
        cut.Find(".visually-hidden").TextContent.ShouldBe("Sæki gögn...");
    }

    [Fact]
    public void ShowsErrorMessage_WhenLoaderThrows()
    {
        // Arrange
        static async Task<string?> FailingLoader()
        {
            await Task.Yield();
            throw new HttpRequestException("Server error");
        }

        RenderFragment<string> childContent = _ => builder => { };

        // Act
        IRenderedComponent<DataLoader<string>> cut = _context.Render<DataLoader<string>>(
            p => p.Add(c => c.Loader, FailingLoader)
                  .Add(c => c.Noun, "gögn")
                  .Add(c => c.ChildContent, childContent));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("[role='alert']").ShouldNotBeNull();
            cut.Find("[role='alert']").TextContent.ShouldContain("gögn");
        });
    }

    [Fact]
    public async Task ShowsTheNewDataWithoutTheSpinner_WhenReloadedSilently()
    {
        // Arrange
        IRenderedComponent<DataLoader<string>> cut = RenderLoader(() => Task.FromResult<string?>("first"));
        await cut.WaitForAssertionAsync(() => cut.Find(".result").TextContent.ShouldBe("first"));
        TaskCompletionSource<string?> reload = new();
        Task reloading = cut.InvokeAsync(() => cut.Instance.ReloadSilentlyAsync(() => reload.Task));

        // Act
        cut.FindAll("[role='status']").ShouldBeEmpty();
        cut.Find(".result").TextContent.ShouldBe("first");
        reload.SetResult("second");
        await reloading;

        // Assert
        await cut.WaitForAssertionAsync(() => cut.Find(".result").TextContent.ShouldBe("second"));
    }

    [Fact]
    public async Task KeepsTheShownData_WhenASilentReloadFails()
    {
        // Arrange
        IRenderedComponent<DataLoader<string>> cut = RenderLoader(() => Task.FromResult<string?>("first"));
        await cut.WaitForAssertionAsync(() => cut.Find(".result").TextContent.ShouldBe("first"));

        // Act
        await cut.InvokeAsync(() => cut.Instance.ReloadSilentlyAsync(() => throw new HttpRequestException("Server error")));

        // Assert
        cut.Find(".result").TextContent.ShouldBe("first");
        cut.FindAll("[role='alert']").ShouldBeEmpty();
    }

    [Fact]
    public async Task KeepsTheShownData_WhenASilentReloadFindsNothing()
    {
        // Arrange
        IRenderedComponent<DataLoader<string>> cut = RenderLoader(() => Task.FromResult<string?>("first"));
        await cut.WaitForAssertionAsync(() => cut.Find(".result").TextContent.ShouldBe("first"));

        // Act
        await cut.InvokeAsync(() => cut.Instance.ReloadSilentlyAsync(() => Task.FromResult<string?>(null)));

        // Assert
        cut.Find(".result").TextContent.ShouldBe("first");
        cut.FindAll("[role='alert']").ShouldBeEmpty();
    }

    [Fact]
    public void ShowsNotFoundMessage_WhenLoaderReturnsNull()
    {
        // Arrange
        static Task<string?> NullLoader() => Task.FromResult<string?>(null);
        RenderFragment<string> childContent = _ => builder => { };

        // Act
        IRenderedComponent<DataLoader<string>> cut = _context.Render<DataLoader<string>>(
            p => p.Add(c => c.Loader, NullLoader)
                  .Add(c => c.Noun, "keppanda")
                  .Add(c => c.ChildContent, childContent));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("[role='alert']").ShouldNotBeNull();
            cut.Find("[role='alert']").TextContent.ShouldContain("Keppanda");
            cut.Find("[role='alert']").TextContent.ShouldContain("fannst ekki");
        });
    }

    [Fact]
    public void RendersChildContent_WhenLoaderReturnsData()
    {
        // Arrange
        static Task<string?> SuccessLoader() => Task.FromResult<string?>("hello");
        RenderFragment<string> childContent = data => builder =>
            builder.AddMarkupContent(0, $"<span class='result'>{data}</span>");

        // Act
        IRenderedComponent<DataLoader<string>> cut = _context.Render<DataLoader<string>>(
            p => p.Add(c => c.Loader, SuccessLoader)
                  .Add(c => c.Noun, "gögn")
                  .Add(c => c.ChildContent, childContent));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find(".result").TextContent.ShouldBe("hello");
        });
    }

    [Fact]
    public void ErrorState_HasRetryButton_ThatResetsToLoading()
    {
        // Arrange
        TaskCompletionSource<string?> tcs = new();
        int callCount = 0;
        RenderFragment<string> childContent = _ => builder => { };

        Task<string?> Loader()
        {
            callCount++;
            if (callCount == 1)
            {
                throw new HttpRequestException("fail");
            }

            return tcs.Task;
        }

        // Act
        IRenderedComponent<DataLoader<string>> cut = _context.Render<DataLoader<string>>(
            p => p.Add(c => c.Loader, Loader)
                  .Add(c => c.Noun, "gögn")
                  .Add(c => c.ChildContent, childContent));

        cut.WaitForAssertion(() =>
        {
            cut.Find(".retry-btn").ShouldNotBeNull();
        });

        // Act — click retry resets to loading state
        cut.Find(".retry-btn").Click();

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("[role='status']").ShouldNotBeNull();
        });
    }

    [Fact]
    public void NotFoundState_DoesNotHaveRetryButton()
    {
        // Arrange
        static Task<string?> NullLoader() => Task.FromResult<string?>(null);
        RenderFragment<string> childContent = _ => builder => { };

        // Act
        IRenderedComponent<DataLoader<string>> cut = _context.Render<DataLoader<string>>(
            p => p.Add(c => c.Loader, NullLoader)
                  .Add(c => c.Noun, "gögn")
                  .Add(c => c.ChildContent, childContent));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.FindAll(".retry-btn").Count.ShouldBe(0);
        });
    }

    [Fact]
    public void CapitalizesFirstLetterOfNoun_InNotFoundMessage()
    {
        // Arrange
        static Task<string?> NullLoader() => Task.FromResult<string?>(null);
        RenderFragment<string> childContent = _ => builder => { };

        // Act
        IRenderedComponent<DataLoader<string>> cut = _context.Render<DataLoader<string>>(
            p => p.Add(c => c.Loader, NullLoader)
                  .Add(c => c.Noun, "mót")
                  .Add(c => c.ChildContent, childContent));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("[role='alert']").TextContent.ShouldContain("Mót fannst ekki");
        });
    }

    [Fact]
    public void KeepsServerRenderedData_WithoutCallingLoader_WhenVisitorIsSignedOut()
    {
        // Arrange
        BunitPersistentComponentState state = _context.AddPersistentState();
        RenderPrerendered("kept", state);
        int calls = 0;
        Task<string?> Loader()
        {
            calls++;
            return new TaskCompletionSource<string?>().Task;
        }

        // Act
        IRenderedComponent<DataLoader<string>> cut = RenderLoader(Loader);

        // Assert
        cut.Find(".result").TextContent.ShouldBe("kept");
        cut.FindAll("[role='status']").Count.ShouldBe(0);
        calls.ShouldBe(0);
    }

    [Fact]
    public void InvokesOnLoadedWithKeptData_WhenVisitorIsSignedOut()
    {
        // Arrange
        BunitPersistentComponentState state = _context.AddPersistentState();
        RenderPrerendered("kept", state);
        string? loaded = null;

        // Act
        _context.Render<DataLoader<string>>(
            p => p.Add(c => c.Loader, () => new TaskCompletionSource<string?>().Task)
                  .Add(c => c.Noun, "gögn")
                  .Add(c => c.OnLoaded, (string data) => loaded = data)
                  .Add(c => c.ChildContent, ResultContent));

        // Assert
        loaded.ShouldBe("kept");
    }

    [Fact]
    public void ShowsKeptDataWithoutSpinnerThenReplacesIt_WhenUserIsSignedIn()
    {
        // Arrange
        BunitAuthorizationContext authorization = _context.AddAuthorization();
        BunitPersistentComponentState state = _context.AddPersistentState();
        RenderPrerendered("anonymous", state);
        authorization.SetAuthorized("user");
        TaskCompletionSource<string?> tcs = new();

        // Act
        IRenderedComponent<DataLoader<string>> cut = RenderLoader(() => tcs.Task);

        // Assert
        cut.Find(".result").TextContent.ShouldBe("anonymous");
        cut.FindAll("[role='status']").Count.ShouldBe(0);
        tcs.SetResult("signed-in");
        cut.WaitForAssertion(() => cut.Find(".result").TextContent.ShouldBe("signed-in"));
    }

    [Fact]
    public void ShowsNotFound_WhenSignedInReloadReturnsNull()
    {
        // Arrange
        BunitAuthorizationContext authorization = _context.AddAuthorization();
        BunitPersistentComponentState state = _context.AddPersistentState();
        RenderPrerendered("anonymous", state);
        authorization.SetAuthorized("user");

        // Act
        IRenderedComponent<DataLoader<string>> cut = RenderLoader(() => Task.FromResult<string?>(null));

        // Assert
        cut.WaitForAssertion(() => cut.Find("[role='alert']").TextContent.ShouldContain("fannst ekki"));
    }

    [Fact]
    public void KeepsData_WhenSerializedJsonIsExactlyAtLimit()
    {
        // Arrange
        BunitPersistentComponentState state = _context.AddPersistentState();
        string atLimit = new('a', (400 * 1024) - 2);
        RenderPrerendered(atLimit, state);
        int calls = 0;

        // Act
        RenderLoader(() =>
        {
            calls++;
            return Task.FromResult<string?>("fresh");
        });

        // Assert
        calls.ShouldBe(0);
    }

    [Fact]
    public void LoadsAgain_WhenSerializedJsonExceedsLimit()
    {
        // Arrange
        BunitPersistentComponentState state = _context.AddPersistentState();
        string overLimit = new('a', (400 * 1024) - 1);
        RenderPrerendered(overLimit, state);

        // Act
        IRenderedComponent<DataLoader<string>> cut = RenderLoader(() => Task.FromResult<string?>("fresh"));

        // Assert
        cut.WaitForAssertion(() => cut.Find(".result").TextContent.ShouldBe("fresh"));
    }

    [Fact]
    public void LoadsAgain_WhenDataCannotBeSerialized()
    {
        // Arrange
        BunitPersistentComponentState state = _context.AddPersistentState();
        Node cyclic = new();
        cyclic.Next = cyclic;
        IRenderedComponent<DataLoader<Node>> prerendered = _context.Render<DataLoader<Node>>(
            p => p.Add(c => c.Loader, () => Task.FromResult<Node?>(cyclic))
                  .Add(c => c.Noun, "gögn")
                  .Add(c => c.ChildContent, _ => builder => builder.AddMarkupContent(0, "<span class='result'>node</span>")));
        prerendered.Find(".result").TextContent.ShouldBe("node");
        state.TriggerOnPersisting();
        int calls = 0;

        // Act
        _context.Render<DataLoader<Node>>(
            p => p.Add(c => c.Loader, () =>
            {
                calls++;
                return Task.FromResult<Node?>(new Node());
            })
                  .Add(c => c.Noun, "gögn")
                  .Add(c => c.ChildContent, _ => builder => { }));

        // Assert
        calls.ShouldBe(1);
    }

    [Fact]
    public void LoadsAgain_WhenServerRenderFoundNothing()
    {
        // Arrange
        BunitPersistentComponentState state = _context.AddPersistentState();
        RenderLoader(() => Task.FromResult<string?>(null));
        state.TriggerOnPersisting();

        // Act
        IRenderedComponent<DataLoader<string>> cut = RenderLoader(() => Task.FromResult<string?>("fresh"));

        // Assert
        cut.WaitForAssertion(() => cut.Find(".result").TextContent.ShouldBe("fresh"));
    }

    [Fact]
    public void LoadsAgain_WhenServerRenderFailed()
    {
        // Arrange
        BunitPersistentComponentState state = _context.AddPersistentState();
        RenderLoader(() => throw new HttpRequestException("fail"));
        state.TriggerOnPersisting();

        // Act
        IRenderedComponent<DataLoader<string>> cut = RenderLoader(() => Task.FromResult<string?>("fresh"));

        // Assert
        cut.WaitForAssertion(() => cut.Find(".result").TextContent.ShouldBe("fresh"));
    }

    [Fact]
    public void DoesNotShowKeptData_WhenLoaderKeyDiffers()
    {
        // Arrange
        BunitPersistentComponentState state = _context.AddPersistentState();
        _context.Render(KeyedLoader(2024, () => Task.FromResult<string?>("data-2024")));
        state.TriggerOnPersisting();
        TaskCompletionSource<string?> tcs = new();

        // Act
        IRenderedComponent<IComponent> cut = _context.Render(KeyedLoader(2023, () => tcs.Task));

        // Assert
        cut.FindAll(".result").Count.ShouldBe(0);
        cut.Find("[role='status']").ShouldNotBeNull();
    }

    [Fact]
    public void ShowsKeptData_WhenLoaderKeyMatches()
    {
        // Arrange
        BunitPersistentComponentState state = _context.AddPersistentState();
        _context.Render(KeyedLoader(2024, () => Task.FromResult<string?>("data-2024")));
        state.TriggerOnPersisting();

        // Act
        IRenderedComponent<IComponent> cut = _context.Render(
            KeyedLoader(2024, () => new TaskCompletionSource<string?>().Task));

        // Assert
        cut.Find(".result").TextContent.ShouldBe("data-2024");
    }

    [Fact]
    public void ShowsNotFoundWithoutRetryButton_WhenLoaderThrows404()
    {
        // Act
        IRenderedComponent<DataLoader<string>> cut = RenderLoader(() => throw Failure(HttpStatusCode.NotFound));

        // Assert
        cut.WaitForAssertion(() => cut.Find("[role='alert']").TextContent.Trim().ShouldBe("Gögn fannst ekki."));
        cut.FindAll(".retry-btn").ShouldBeEmpty();
    }

    [Fact]
    public void KeepsNoData_WhenSignedInReloadThrows404()
    {
        // Arrange
        BunitAuthorizationContext authorization = _context.AddAuthorization();
        BunitPersistentComponentState state = _context.AddPersistentState();
        RenderPrerendered("anonymous", state);
        authorization.SetAuthorized("user");

        // Act
        IRenderedComponent<DataLoader<string>> cut = RenderLoader(() => throw Failure(HttpStatusCode.NotFound));

        // Assert
        cut.WaitForAssertion(() => cut.Find("[role='alert']").TextContent.ShouldContain("fannst ekki"));
        cut.Instance.KeptData.ShouldBeNull();
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(null)]
    public void ShowsErrorWithRetryButton_WhenRequestFailsWithoutA404(HttpStatusCode? status)
    {
        // Act
        IRenderedComponent<DataLoader<string>> cut = RenderLoader(() => throw Failure(status));

        // Assert
        cut.WaitForAssertion(() => cut.Find("[role='alert'] p").TextContent.ShouldBe("Villa kom upp við að sækja gögn. Reyndu aftur síðar."));
        cut.Find(".retry-btn").ShouldNotBeNull();
    }

    [Fact]
    public void ShowsErrorWithRetryButton_WhenLoaderThrowsAnotherException()
    {
        // Act
        IRenderedComponent<DataLoader<string>> cut = RenderLoader(() => throw new InvalidOperationException("fail"));

        // Assert
        cut.WaitForAssertion(() => cut.Find(".retry-btn").ShouldNotBeNull());
    }

    [Fact]
    public async Task KeepsTheShownData_WhenASilentReloadThrows404()
    {
        // Arrange
        IRenderedComponent<DataLoader<string>> cut = RenderLoader(() => Task.FromResult<string?>("first"));
        await cut.WaitForAssertionAsync(() => cut.Find(".result").TextContent.ShouldBe("first"));

        // Act
        await cut.InvokeAsync(() => cut.Instance.ReloadSilentlyAsync(() => throw Failure(HttpStatusCode.NotFound)));

        // Assert
        cut.Find(".result").TextContent.ShouldBe("first");
        cut.FindAll("[role='alert']").ShouldBeEmpty();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ShowsNotFoundMessageParameter_WhenNothingIsFound(bool throws404)
    {
        // Arrange
        Func<Task<string?>> loader = throws404
            ? () => throw Failure(HttpStatusCode.NotFound)
            : () => Task.FromResult<string?>(null);

        // Act
        IRenderedComponent<DataLoader<string>> cut = _context.Render<DataLoader<string>>(
            p => p.Add(c => c.Loader, loader)
                  .Add(c => c.Noun, "keppanda")
                  .Add(c => c.NotFoundMessage, "Keppandi fannst ekki.")
                  .Add(c => c.ChildContent, ResultContent));

        // Assert
        cut.WaitForAssertion(() => cut.Find("[role='alert']").TextContent.Trim().ShouldBe("Keppandi fannst ekki."));
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    private static HttpRequestException Failure(HttpStatusCode? status) =>
        new("fail", inner: null, status);

    private static RenderFragment KeyedLoader(int key, Func<Task<string?>> loader) => builder =>
    {
        builder.OpenComponent<DataLoader<string>>(0);
        builder.SetKey(key);
        builder.AddComponentParameter(1, nameof(DataLoader<string>.Loader), loader);
        builder.AddComponentParameter(2, nameof(DataLoader<string>.Noun), "gögn");
        builder.AddComponentParameter(3, nameof(DataLoader<string>.ChildContent), ResultContent);
        builder.CloseComponent();
    };

    private IRenderedComponent<DataLoader<string>> RenderLoader(Func<Task<string?>> loader) =>
        _context.Render<DataLoader<string>>(
            p => p.Add(c => c.Loader, loader)
                  .Add(c => c.Noun, "gögn")
                  .Add(c => c.ChildContent, ResultContent));

    private void RenderPrerendered(string data, BunitPersistentComponentState state)
    {
        RenderLoader(() => Task.FromResult<string?>(data));
        state.TriggerOnPersisting();
    }

    public sealed class Node
    {
        public Node? Next { get; set; }
    }
}
