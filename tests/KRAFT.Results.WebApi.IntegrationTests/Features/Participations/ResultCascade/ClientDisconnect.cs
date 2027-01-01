using KRAFT.Results.WebApi.Abstractions;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Participations.ResultCascade;

// Makes the client go away after its save and before the recalculation, and tells when the API has ended the request.
internal sealed class ClientDisconnect : IDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    private readonly CancellationTokenSource _client = new();
    private readonly TaskCompletionSource _handled = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private volatile bool _armed;

    public void Dispose() => _client.Dispose();

    // The handler goes first in the collection, so it runs before the real handler of the same event.
    internal void Register<TEvent>(IServiceCollection services)
        where TEvent : IDomainEvent
    {
        services.Insert(0, ServiceDescriptor.Scoped<IDomainEventHandler<TEvent>>(serviceProvider =>
            new DisconnectingHandler<TEvent>(this, serviceProvider.GetRequiredService<IHttpContextAccessor>())));
    }

    internal void RegisterEndOfRequest(IServiceCollection services) =>
        services.AddSingleton<IStartupFilter>(new EndOfRequestFilter(this));

    internal async Task SendAsync(Func<CancellationToken, Task<HttpResponseMessage>> send)
    {
        _armed = true;
        await Should.ThrowAsync<OperationCanceledException>(() => send(_client.Token));
        await _handled.Task.WaitAsync(Timeout, CancellationToken.None);
        _armed = false;
    }

    private async Task DisconnectAsync(HttpContext httpContext)
    {
        if (!_armed)
        {
            return;
        }

        TaskCompletionSource aborted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        await using CancellationTokenRegistration registration = httpContext.RequestAborted.Register(aborted.SetResult);
        await _client.CancelAsync();
        await aborted.Task.WaitAsync(Timeout, CancellationToken.None);
    }

    private sealed class DisconnectingHandler<TEvent>(ClientDisconnect disconnect, IHttpContextAccessor httpContextAccessor) : IDomainEventHandler<TEvent>
        where TEvent : IDomainEvent
    {
        public Task HandleAsync(TEvent domainEvent, CancellationToken cancellationToken) =>
            disconnect.DisconnectAsync(httpContextAccessor.HttpContext!);

        public Task HandleAsync(IDomainEvent domainEvent, CancellationToken cancellationToken) =>
            HandleAsync((TEvent)domainEvent, cancellationToken);
    }

    private sealed class EndOfRequestFilter(ClientDisconnect disconnect) : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use(async (HttpContext httpContext, RequestDelegate nextMiddleware) =>
            {
                try
                {
                    await nextMiddleware(httpContext);
                }
                finally
                {
                    if (disconnect._armed)
                    {
                        disconnect._handled.TrySetResult();
                    }
                }
            });
            next(app);
        };
    }
}
