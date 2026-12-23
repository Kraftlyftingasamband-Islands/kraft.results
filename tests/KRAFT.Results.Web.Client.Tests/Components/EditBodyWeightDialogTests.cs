using Bunit;

using KRAFT.Results.Web.Client.Components;

using Microsoft.AspNetCore.Components;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Components;

public sealed class EditBodyWeightDialogTests : IDisposable
{
    private readonly BunitContext _context = new();
    private decimal? _saved;

    public EditBodyWeightDialogTests()
    {
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
    }

    [Fact]
    public async Task PrefillsWithTwoDecimals_WhenOpened()
    {
        IRenderedComponent<EditBodyWeightDialog> cut = RenderDialog(82.5m);

        await cut.InvokeAsync(() => cut.Instance.ShowAsync());

        cut.Find("input").GetAttribute("value").ShouldBe("82,50");
    }

    [Theory]
    [InlineData(",")]
    [InlineData(".")]
    public async Task KeepsTypedTextAndSaves_WhenTypingOneCharacterAtATime(string separator)
    {
        IRenderedComponent<EditBodyWeightDialog> cut = RenderDialog(0m);
        await cut.InvokeAsync(() => cut.Instance.ShowAsync());

        foreach (string typed in new[] { "8", "82", "82" + separator, "82" + separator + "5" })
        {
            await cut.Find("input").InputAsync(new ChangeEventArgs { Value = typed });
            cut.Find("input").GetAttribute("value").ShouldBe(typed);
        }

        await cut.Find("form").SubmitAsync();

        _saved.ShouldBe(82.5m);
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("0")]
    [InlineData("-5")]
    public async Task DisablesSave_WhenValueIsNotPositiveWeight(string text)
    {
        IRenderedComponent<EditBodyWeightDialog> cut = RenderDialog(80m);
        await cut.InvokeAsync(() => cut.Instance.ShowAsync());

        await cut.Find("input").InputAsync(new ChangeEventArgs { Value = text });

        cut.Find("button[type=submit]").HasAttribute("disabled").ShouldBeTrue();
    }

    [Theory]
    [InlineData("82,")]
    [InlineData("82.")]
    public async Task EnablesSave_WhenTrailingSeparator(string text)
    {
        IRenderedComponent<EditBodyWeightDialog> cut = RenderDialog(80m);
        await cut.InvokeAsync(() => cut.Instance.ShowAsync());

        await cut.Find("input").InputAsync(new ChangeEventArgs { Value = text });

        cut.Find("button[type=submit]").HasAttribute("disabled").ShouldBeFalse();
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    private IRenderedComponent<EditBodyWeightDialog> RenderDialog(decimal current)
    {
        return _context.Render<EditBodyWeightDialog>(p => p
            .Add(c => c.Id, "bw")
            .Add(c => c.AthleteName, "Test")
            .Add(c => c.CurrentWeight, current)
            .Add(c => c.OnSave, EventCallback.Factory.Create<decimal>(this, w => _saved = w)));
    }
}
