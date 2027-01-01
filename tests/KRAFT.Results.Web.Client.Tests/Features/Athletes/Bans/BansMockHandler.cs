using System.Net;
using System.Net.Http.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Contracts.Claims;

namespace KRAFT.Results.Web.Client.Tests.Features.Athletes.Bans;

internal sealed class BansMockHandler(List<AthleteBan> bans) : HttpMessageHandler
{
    private readonly Queue<(HttpStatusCode Status, string? ErrorCode)> _writeResponses = new();
    private readonly Queue<HttpStatusCode> _listResponses = new();

    internal List<(HttpMethod Method, string Path, string? Body)> Requests { get; } = [];

    internal List<AthleteBan> Bans { get; } = bans;

    // While set and not completed, writes wait for it.
    internal TaskCompletionSource? WriteGate { get; set; }

    internal TaskCompletionSource? ListGate { get; set; }

    // Replaces the body of a successful list answer.
    internal string? ListBody { get; set; }

    internal AthleteClaimState ClaimState { get; set; } = AthleteClaimState.NotOffered;

    internal int ListRequestCount => Requests.Count(r => r.Method == HttpMethod.Get && r.Path.EndsWith("/bans", StringComparison.Ordinal));

    internal int AthleteRequestCount => Requests.Count(r => r.Method == HttpMethod.Get && r.Path == "/athletes/test-athlete");

    internal IEnumerable<(HttpMethod Method, string Path, string? Body)> Writes => Requests.Where(r => r.Method != HttpMethod.Get);

    internal void RespondToNextWrite(HttpStatusCode status, string? errorCode = null) => _writeResponses.Enqueue((status, errorCode));

    internal void RespondToNextList(HttpStatusCode status) => _listResponses.Enqueue(status);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        string path = request.RequestUri?.AbsolutePath ?? string.Empty;
        string? body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        Requests.Add((request.Method, path, body));

        if (request.Method != HttpMethod.Get)
        {
            return await WriteAsync(request.Method);
        }

        if (path.EndsWith("/bans", StringComparison.Ordinal))
        {
            if (ListGate is not null)
            {
                await ListGate.Task;
            }

            HttpStatusCode listStatus = _listResponses.Count > 0 ? _listResponses.Dequeue() : HttpStatusCode.OK;
            if (listStatus != HttpStatusCode.OK)
            {
                return new HttpResponseMessage(listStatus);
            }

            return ListBody is null ? Json(Bans.ToList()) : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(ListBody) };
        }

        if (path == "/athletes/test-athlete")
        {
            return Json(new AthleteDetails("test-athlete", "Test Athlete", 1990, null, null, null, null, null, "Opinn flokkur", "-83"));
        }

        if (path.EndsWith("/claim", StringComparison.Ordinal))
        {
            return Json(ClaimState);
        }

        if (path.EndsWith("/kennitala", StringComparison.Ordinal))
        {
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }

        // Every other list the athlete page reads.
        return Json(Array.Empty<object>());
    }

    private static HttpResponseMessage Json<T>(T value) => new(HttpStatusCode.OK) { Content = JsonContent.Create(value) };

    private async Task<HttpResponseMessage> WriteAsync(HttpMethod method)
    {
        if (WriteGate is not null)
        {
            await WriteGate.Task;
        }

        HttpStatusCode success = method == HttpMethod.Post ? HttpStatusCode.Created : HttpStatusCode.NoContent;
        (HttpStatusCode status, string? errorCode) = _writeResponses.Count > 0
            ? _writeResponses.Dequeue()
            : (success, null);

        HttpResponseMessage response = new(status);

        if (errorCode is not null)
        {
            response.Content = JsonContent.Create(new ErrorResponse(errorCode, "error"));
        }

        return response;
    }
}
