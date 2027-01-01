using System.Collections.Concurrent;
using System.Text.RegularExpressions;

using Microsoft.Playwright;

using Shouldly;

namespace KRAFT.Results.Web.E2ETests.Features.Platforms;

// The page's connection to its Blazor circuit, routed through Playwright so that a test can cut it.
internal sealed partial class CircuitConnection
{
    private const string Negotiate = "**/_blazor/negotiate**";

    private readonly IPage _page;
    private readonly ConcurrentStack<IWebSocketRoute> _sockets = new();

    private CircuitConnection(IPage page) => _page = page;

    // Only a socket that the page opens after this call can be cut.
    internal static async Task<CircuitConnection> RouteAsync(IPage page)
    {
        CircuitConnection connection = new(page);
        await page.RouteWebSocketAsync(CircuitSocket(), socket =>
        {
            socket.ConnectToServer();
            connection._sockets.Push(socket);
        });
        return connection;
    }

    // Each reconnect and reload opens a new socket, so the latest one is the live one.
    internal async Task DropAsync()
    {
        _sockets.TryPeek(out IWebSocketRoute? socket).ShouldBeTrue("the page has opened no circuit socket");
        await socket.CloseAsync(new WebSocketRouteCloseOptions { Code = 3001 });
    }

    // Returns the call that lets the held and all later reconnect requests through.
    internal async Task<Action> HoldReconnectAsync()
    {
        TaskCompletionSource released = new(TaskCreationOptions.RunContinuationsAsynchronously);
        await _page.RouteAsync(Negotiate, async route =>
        {
            await released.Task;
            await route.ContinueAsync();
        });
        return released.SetResult;
    }

    internal Task BlockReconnectAsync() => _page.RouteAsync(Negotiate, route => route.AbortAsync());

    internal Task AllowReconnectAsync() => _page.UnrouteAsync(Negotiate);

    // Sends the request a closing page sends, so that the server drops this page's circuit while the page stays open.
    // Blazor.disconnect() keeps reconnecting only when the browser reports that the request was not sent.
    internal async Task ForgetCircuitAsync()
    {
        int status = await _page.EvaluateAsync<int>(
            """
            async () => {
                const send = navigator.sendBeacon.bind(navigator);
                let body = null;
                navigator.sendBeacon = (_, data) => { body = data; return false; };
                try { Blazor.disconnect(); } finally { navigator.sendBeacon = send; }
                const response = await fetch('_blazor/disconnect', { method: 'POST', body });
                return response.status;
            }
            """);
        status.ShouldBe(200, "the server did not accept the request to drop the circuit");
    }

    [GeneratedRegex(@"/_blazor(\?|$)")]
    private static partial Regex CircuitSocket();
}
