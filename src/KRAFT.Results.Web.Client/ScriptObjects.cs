using Microsoft.JSInterop;

namespace KRAFT.Results.Web.Client;

public static class ScriptObjects
{
    // For a component that is being removed. The handle's script has a dispose function.
    public static async Task ReleaseAsync(IJSObjectReference? handle, IJSObjectReference? module)
    {
        try
        {
            if (handle is not null)
            {
                await handle.InvokeVoidAsync("dispose");
                await handle.DisposeAsync();
            }

            if (module is not null)
            {
                await module.DisposeAsync();
            }
        }
        catch (Exception ex) when (ex is JSDisconnectedException or OperationCanceledException)
        {
            // The connection is lost, and the script goes with the page.
        }
    }
}
