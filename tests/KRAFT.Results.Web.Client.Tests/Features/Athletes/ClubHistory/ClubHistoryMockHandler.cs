using System.Net;
using System.Net.Http.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Contracts.Clubs;

namespace KRAFT.Results.Web.Client.Tests.Features.Athletes.ClubHistory;

internal sealed class ClubHistoryMockHandler(List<AthleteClubHistoryEntryDetails> entries) : HttpMessageHandler
{
    private readonly Queue<(HttpStatusCode Status, string? ErrorCode)> _writeResponses = new();
    private readonly Queue<(HttpStatusCode Status, string? ErrorCode, string Description)> _previewResponses = new();

    internal static List<ClubOption> Clubs { get; } =
    [
        new(1, "Ármann"),
        new(2, "Massi"),
        new(3, "Stjarnan"),
        new(4, "Breiðablik"),
    ];

    internal List<(HttpMethod Method, string Path, string? Body)> Requests { get; } = [];

    internal int EntriesRequestCount => Requests.Count(r => r.Method == HttpMethod.Get && r.Path.EndsWith("/clubhistory/entries", StringComparison.Ordinal));

    internal int ChangedResultCount { get; set; }

    internal void RespondToNextWrite(HttpStatusCode status, string? errorCode = null) => _writeResponses.Enqueue((status, errorCode));

    internal void RespondToNextPreview(HttpStatusCode status, string errorCode, string description = "error") =>
        _previewResponses.Enqueue((status, errorCode, description));

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        string path = request.RequestUri?.AbsolutePath ?? string.Empty;
        string? body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        Requests.Add((request.Method, request.RequestUri?.PathAndQuery ?? path, body));

        if (request.Method == HttpMethod.Get)
        {
            if (path.EndsWith("/clubhistory/entries", StringComparison.Ordinal))
            {
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(entries) };
            }

            if (path.EndsWith("preview", StringComparison.Ordinal))
            {
                if (_previewResponses.Count > 0)
                {
                    (HttpStatusCode previewStatus, string? previewError, string description) = _previewResponses.Dequeue();
                    return new HttpResponseMessage(previewStatus) { Content = JsonContent.Create(new ErrorResponse(previewError!, description)) };
                }

                return new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new ClubHistoryChangePreview(ChangedResultCount)) };
            }

            if (path == "/teams/options")
            {
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(Clubs) };
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }

        (HttpStatusCode status, string? errorCode) = _writeResponses.Count > 0
            ? _writeResponses.Dequeue()
            : (SuccessStatus(request.Method), null);

        HttpResponseMessage response = new(status);

        if (errorCode is not null)
        {
            response.Content = JsonContent.Create(new ErrorResponse(errorCode, "error"));
        }

        return response;
    }

    private static HttpStatusCode SuccessStatus(HttpMethod method)
    {
        if (method == HttpMethod.Post)
        {
            return HttpStatusCode.Created;
        }

        return method == HttpMethod.Delete ? HttpStatusCode.NoContent : HttpStatusCode.OK;
    }
}
