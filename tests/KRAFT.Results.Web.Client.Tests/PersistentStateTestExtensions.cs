using Bunit;
using Bunit.TestDoubles;

using Microsoft.AspNetCore.Components.Infrastructure;

namespace KRAFT.Results.Web.Client.Tests;

internal static class PersistentStateTestExtensions
{
    // AddRazorComponents registers the [PersistentState] value provider in the app; bUnit does not.
    internal static BunitPersistentComponentState AddPersistentState(this BunitContext context)
    {
        context.Services.AddSupplyValueFromPersistentComponentStateProvider();
        return context.AddBunitPersistentComponentState();
    }
}
