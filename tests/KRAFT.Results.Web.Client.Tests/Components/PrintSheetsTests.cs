using Bunit;

using KRAFT.Results.Web.Client.Components;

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

    private IRenderedComponent<PrintSheets> Render(PaperOrientation orientation, int margin) =>
        _context.Render<PrintSheets>(parameters => parameters
            .Add(p => p.Orientation, orientation)
            .Add(p => p.MarginMillimetres, margin)
            .AddChildContent("<section>Blað</section>"));
}
