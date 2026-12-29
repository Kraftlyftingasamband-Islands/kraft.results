using System.Collections.Concurrent;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace KRAFT.Results.Web.E2ETests;

// Sits between the web host and the API, so a test can hold back an answer the browser never sees: the page runs as
// Blazor Server and asks the API from the server. Every request passes unchanged unless a test holds it.
public sealed class ApiProxy : IAsyncDisposable
{
    private static readonly HashSet<string> HopByHopHeaders = new(StringComparer.OrdinalIgnoreCase)
    {
        "Connection",
        "Keep-Alive",
        "Transfer-Encoding",
        "Upgrade",
        "Proxy-Connection",
        "TE",
        "Trailer",
    };

    private readonly ConcurrentDictionary<HeldRequest, byte> _holds = new();
    private readonly TaskCompletionSource<Uri> _target = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly SocketsHttpHandler _handler = new() { AllowAutoRedirect = false, UseCookies = false };
    private readonly HttpClient _client;
    private readonly WebApplication _app;

    private ApiProxy(WebApplication app)
    {
        _app = app;

        // Event streams stay open for the whole test run.
        _client = new HttpClient(_handler, disposeHandler: false)
        {
            Timeout = Timeout.InfiniteTimeSpan,
        };
    }

    public Uri BaseAddress { get; private set; } = null!;

    public static async Task<ApiProxy> StartAsync()
    {
        WebApplicationBuilder builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        WebApplication app = builder.Build();
        ApiProxy proxy = new(app);
        app.Run(proxy.ForwardAsync);
        await app.StartAsync();

        string address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        proxy.BaseAddress = new Uri(address);
        return proxy;
    }

    // Known only once the API has an endpoint; requests wait for it until then.
    public void SetTarget(Uri target) => _target.TrySetResult(target);

    // The first request whose path and query match is held until the test releases it.
    public HeldRequest Hold(Func<string, bool> matches)
    {
        HeldRequest hold = new(matches);
        _holds.TryAdd(hold, 0);
        return hold;
    }

    public async ValueTask DisposeAsync()
    {
        foreach (HeldRequest hold in _holds.Keys)
        {
            hold.Release();
        }

        await _app.DisposeAsync();
        _client.Dispose();
        _handler.Dispose();
    }

    private async Task ForwardAsync(HttpContext context)
    {
        string pathAndQuery = context.Request.Path + context.Request.QueryString;
        HeldRequest? hold = _holds.Keys.FirstOrDefault(h => h.Matches(pathAndQuery));

        if (hold is not null && _holds.TryRemove(hold, out _))
        {
            hold.MarkArrived();
            await hold.Released;
        }

        try
        {
            await ForwardUnchangedAsync(context, pathAndQuery);
        }
        finally
        {
            hold?.MarkAnswered();
        }
    }

    private async Task ForwardUnchangedAsync(HttpContext context, string pathAndQuery)
    {
        Uri target = await _target.Task.WaitAsync(TimeSpan.FromMinutes(2), context.RequestAborted);

        using HttpRequestMessage request = new(new HttpMethod(context.Request.Method), new Uri(target, pathAndQuery));

        if (context.Request.ContentLength > 0 || context.Request.Headers.TransferEncoding.Count > 0)
        {
            request.Content = new StreamContent(context.Request.Body);
        }

        foreach (KeyValuePair<string, Microsoft.Extensions.Primitives.StringValues> header in context.Request.Headers)
        {
            if (HopByHopHeaders.Contains(header.Key) || string.Equals(header.Key, "Host", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (!request.Headers.TryAddWithoutValidation(header.Key, header.Value.ToArray()))
            {
                request.Content?.Headers.TryAddWithoutValidation(header.Key, header.Value.ToArray());
            }
        }

        using HttpResponseMessage response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, context.RequestAborted);

        context.Response.StatusCode = (int)response.StatusCode;
        foreach (KeyValuePair<string, IEnumerable<string>> header in response.Headers.Concat(response.Content.Headers))
        {
            if (!HopByHopHeaders.Contains(header.Key))
            {
                context.Response.Headers[header.Key] = header.Value.ToArray();
            }
        }

        // Copied a read at a time and flushed, so an event stream reaches the web host as each event is written.
        await using Stream body = await response.Content.ReadAsStreamAsync(context.RequestAborted);
        byte[] buffer = new byte[8192];
        int read;
        while ((read = await body.ReadAsync(buffer, context.RequestAborted)) > 0)
        {
            await context.Response.Body.WriteAsync(buffer.AsMemory(0, read), context.RequestAborted);
            await context.Response.Body.FlushAsync(context.RequestAborted);
        }
    }

    public sealed class HeldRequest
    {
        private readonly Func<string, bool> _matches;
        private readonly TaskCompletionSource _arrived = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _answered = new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal HeldRequest(Func<string, bool> matches)
        {
            _matches = matches;
        }

        // Completes when the request reaches the proxy and is being held.
        public Task Arrived => _arrived.Task;

        // Completes when the API's answer has been passed on in full.
        public Task Answered => _answered.Task;

        internal Task Released => _released.Task;

        public void Release() => _released.TrySetResult();

        internal bool Matches(string pathAndQuery) => _matches(pathAndQuery);

        internal void MarkArrived() => _arrived.TrySetResult();

        internal void MarkAnswered() => _answered.TrySetResult();
    }
}
