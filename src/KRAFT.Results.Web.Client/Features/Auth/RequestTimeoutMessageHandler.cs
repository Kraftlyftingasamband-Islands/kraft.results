using System.Net.Mime;

namespace KRAFT.Results.Web.Client.Features.Auth;

// Ends a request the API does not answer in time as a lost connection does, with HttpRequestException, which every
// component handles. HttpClient.Timeout throws TaskCanceledException instead.
public sealed class RequestTimeoutMessageHandler : DelegatingHandler
{
    private readonly TimeSpan _limit;
    private readonly TimeProvider _timeProvider;

    public RequestTimeoutMessageHandler(TimeSpan limit, TimeProvider timeProvider)
    {
        _limit = limit;
        _timeProvider = timeProvider;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        using CancellationTokenSource limit = new(_limit, _timeProvider);
        using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, limit.Token);
        HttpResponseMessage? response = null;

        try
        {
            response = await base.SendAsync(request, linked.Token);

            // HttpClient reads the body only after this handler has returned, when the limit no longer applies, so the
            // body is read here. An event stream has no end to wait for.
            if (response.Content.Headers.ContentType?.MediaType != MediaTypeNames.Text.EventStream)
            {
                await response.Content.LoadIntoBufferAsync(linked.Token);
            }

            return response;
        }
        catch (OperationCanceledException ex) when (limit.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            response?.Dispose();
            throw new HttpRequestException(
                $"The API did not answer in full within {_limit.TotalSeconds} seconds.",
                new TimeoutException(ex.Message, ex));
        }
        catch
        {
            response?.Dispose();
            throw;
        }
    }
}
