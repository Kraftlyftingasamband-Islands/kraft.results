using Microsoft.AspNetCore.Components.Web;

namespace KRAFT.Results.Web.Client.Components;

/// <summary>
/// Tap state of a record tooltip. <see langword="null"/> leaves it to CSS hover and focus;
/// a tap forces it open or closed, and Escape forces it closed (WCAG 2.2 SC 1.4.13 dismissible).
/// </summary>
internal sealed class RecordTooltipState
{
    public string Id { get; } = $"tip-{Guid.NewGuid():N}";

    public bool? Open { get; private set; }

    public string AriaExpanded => Open == true ? "true" : "false";

    public void Toggle() => Open = Open != true;

    public void Reset() => Open = null;

    public void HandleKeyDown(KeyboardEventArgs e)
    {
        if (e.Key == "Escape")
        {
            Open = false;
        }
    }
}
