using Bunit;

using KRAFT.Results.Web.Client.Components;

using Microsoft.AspNetCore.Components;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Components;

public sealed class PrintSheetsTests : IAsyncDisposable
{
    private readonly BunitContext _context = new();
    private readonly BunitJSModuleInterop _handle;

    public PrintSheetsTests()
    {
        _handle = _context.JSInterop
            .SetupModule("./Components/PrintSheets.razor.js")
            .SetupModule(invocation => invocation.Identifier == "attach");
        _handle.Mode = JSRuntimeMode.Loose;
    }

    public ValueTask DisposeAsync() => _context.DisposeAsync();

    [Theory]
    [InlineData(PaperOrientation.Portrait, 15, "portrait")]
    [InlineData(PaperOrientation.Landscape, 8, "landscape")]
    public async Task Print_AsksForThePaper(PaperOrientation orientation, int margin, string expected)
    {
        // Arrange
        IRenderedComponent<PrintSheets> cut = Render(orientation, margin);

        // Act
        await cut.InvokeAsync(cut.Instance.Print);

        // Assert
        await cut.WaitForAssertionAsync(() => _handle.VerifyInvoke("print").Arguments.ShouldBe([expected, margin]));
    }

    [Fact]
    public void DoesNotPrint_UntilAsked()
    {
        // Act
        Render(PaperOrientation.Portrait, 15);

        // Assert
        _handle.Invocations.ShouldBeEmpty();
    }

    [Fact]
    public async Task Removal_DisposesTheScript()
    {
        // Arrange
        IRenderedComponent<PrintSheets> cut = Render(PaperOrientation.Portrait, 15);
        await cut.InvokeAsync(cut.Instance.Print);
        await cut.WaitForAssertionAsync(() => _handle.VerifyInvoke("print"));

        // Act
        await _context.DisposeComponentsAsync();

        // Assert
        _handle.VerifyInvoke("dispose");
    }

    [Fact]
    public void ListensToTheButton_WithItsPaper_BeforeAnyPress()
    {
        // Arrange
        ElementReference button = new("first");

        // Act
        IRenderedComponent<PrintSheets> cut = Render(PaperOrientation.Landscape, 8, () => button);

        // Assert
        cut.WaitForAssertion(() => _handle.VerifyInvoke("listen").Arguments.ShouldBe([button, "landscape", 8]));
        _handle.Invocations["print"].ShouldBeEmpty();
    }

    [Fact]
    public void ListensOnce_WhileTheButtonStays()
    {
        // Arrange
        ElementReference button = new("first");
        IRenderedComponent<PrintSheets> cut = Render(PaperOrientation.Portrait, 15, () => button);

        // Act
        cut.Render();

        // Assert
        _handle.Invocations["listen"].Count.ShouldBe(1);
    }

    [Fact]
    public void ListensToANewButton_WhenTheOldOneIsReplaced()
    {
        // Arrange
        ElementReference button = new("first");
        IRenderedComponent<PrintSheets> cut = Render(PaperOrientation.Portrait, 15, () => button);
        button = new ElementReference("second");

        // Act
        cut.Render();

        // Assert
        cut.WaitForAssertion(() => _handle.Invocations["listen"].Select(i => i.Arguments[0]).ShouldBe([new ElementReference("first"), button]));
    }

    [Fact]
    public void StopsListening_WhenTheButtonIsGone()
    {
        // Arrange
        ElementReference? button = new ElementReference("first");
        IRenderedComponent<PrintSheets> cut = Render(PaperOrientation.Portrait, 15, () => button);
        button = null;

        // Act
        cut.Render();

        // Assert
        cut.WaitForAssertion(() => _handle.Invocations["listen"][^1].Arguments[0].ShouldBeNull());
    }

    private IRenderedComponent<PrintSheets> Render(PaperOrientation orientation, int margin, Func<ElementReference?> button) =>
        _context.Render<PrintSheets>(parameters => parameters
            .Add(p => p.Orientation, orientation)
            .Add(p => p.MarginMillimetres, margin)
            .Add(p => p.Button, button)
            .AddChildContent("<section>Blað</section>"));

    private IRenderedComponent<PrintSheets> Render(PaperOrientation orientation, int margin) =>
        _context.Render<PrintSheets>(parameters => parameters
            .Add(p => p.Orientation, orientation)
            .Add(p => p.MarginMillimetres, margin)
            .AddChildContent("<section>Blað</section>"));
}
