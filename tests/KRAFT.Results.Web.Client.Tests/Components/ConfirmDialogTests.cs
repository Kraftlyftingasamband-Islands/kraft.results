using Bunit;

using KRAFT.Results.Web.Client.Components;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Components;

public sealed class ConfirmDialogTests : IDisposable
{
    private readonly BunitContext _context = new();

    [Fact]
    public void ConfirmButtonKeepsDangerStyle_ByDefault()
    {
        // Arrange & Act
        IRenderedComponent<ConfirmDialog> cut = Render(style: null);

        // Assert
        cut.Find(".btn-confirm").ClassList.ShouldNotContain("btn-confirm--primary");
    }

    [Fact]
    public void ConfirmButtonTakesPrimaryStyle_WhenAsked()
    {
        // Arrange & Act
        IRenderedComponent<ConfirmDialog> cut = Render(ConfirmDialogStyle.Primary);

        // Assert
        cut.Find(".btn-confirm").ClassList.ShouldContain("btn-confirm--primary");
    }

    public void Dispose() => _context.Dispose();

    private IRenderedComponent<ConfirmDialog> Render(ConfirmDialogStyle? style) =>
        _context.Render<ConfirmDialog>(p =>
        {
            p.Add(c => c.Id, "test-dialog")
                .Add(c => c.Title, "Titill")
                .Add(c => c.Message, "Skilaboð")
                .Add(c => c.ConfirmLabel, "Staðfesta");

            if (style is ConfirmDialogStyle value)
            {
                p.Add(c => c.ConfirmStyle, value);
            }
        });
}
