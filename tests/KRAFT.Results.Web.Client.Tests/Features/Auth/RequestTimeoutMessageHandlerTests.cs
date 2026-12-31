using System.Net;
using System.Net.Http.Headers;
using System.Text;

using KRAFT.Results.Web.Client.Features.Auth;
using KRAFT.Results.Web.Client.Tests.Features.Users.WaitingRequests;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Auth;

// Calls the handler through HttpMessageInvoker, because HttpClient turns some exceptions into others.
public sealed class RequestTimeoutMessageHandlerTests : IDisposable
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    // Only ends a test whose request never ends.
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(5);

    private readonly ManualTimeProvider _time = new();
    private readonly StubApi _api = new();
    private readonly PushStream _body = new();
    private readonly CancellationTokenSource _caller = new();
    private readonly HttpRequestMessage _request = new(HttpMethod.Get, "https://api.example.test/meets");
    private readonly StreamContent _content;
    private readonly RequestTimeoutMessageHandler _handler;
    private readonly HttpMessageInvoker _invoker;

    public RequestTimeoutMessageHandlerTests()
    {
        _content = new StreamContent(_body);
        _handler = new RequestTimeoutMessageHandler(Limit, _time) { InnerHandler = _api };
        _invoker = new HttpMessageInvoker(_handler, disposeHandler: false);
    }

    public void Dispose()
    {
        _invoker.Dispose();
        _handler.Dispose();
        _request.Dispose();
        _caller.Dispose();
        _content.Dispose();
        _body.Dispose();
        _api.Dispose();
    }

    [Fact]
    public async Task ThrowsHttpRequestException_WhenNoHeadersArriveWithinTheLimit()
    {
        // Arrange
        _api.Answer = NeverAnswer;
        Task<HttpResponseMessage> sending = SendAsync();

        // Act
        _time.Advance(Limit);

        // Assert
        HttpRequestException exception = await Should.ThrowAsync<HttpRequestException>(() => sending.WaitAsync(Patience, Xunit.TestContext.Current.CancellationToken));
        exception.InnerException.ShouldBeOfType<TimeoutException>();
    }

    [Fact]
    public async Task KeepsWaiting_UntilTheLimitHasPassed()
    {
        // Arrange
        TaskCompletionSource<HttpResponseMessage> answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _api.Answer = token => answer.Task.WaitAsync(token);
        Task<HttpResponseMessage> sending = SendAsync();

        // Act
        _time.Advance(Limit - TimeSpan.FromSeconds(1));
        using HttpResponseMessage noContent = new(HttpStatusCode.NoContent);
        answer.SetResult(noContent);

        // Assert
        HttpResponseMessage response = await sending.WaitAsync(Patience, Xunit.TestContext.Current.CancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task ThrowsHttpRequestException_AndClosesTheResponse_WhenTheBodyStalls()
    {
        // Arrange
        AnswerWithBody("application/json");
        _body.Push("[1,");
        Task<HttpResponseMessage> sending = SendAsync();

        // Act
        _time.Advance(Limit);

        // Assert
        HttpRequestException exception = await Should.ThrowAsync<HttpRequestException>(() => sending.WaitAsync(Patience, Xunit.TestContext.Current.CancellationToken));
        exception.InnerException.ShouldBeOfType<TimeoutException>();
        _body.IsClosed.ShouldBeTrue();
    }

    [Fact]
    public async Task ThrowsHttpRequestException_AndClosesTheResponse_WhenTheConnectionDropsDuringTheBody()
    {
        // Arrange
        AnswerWithBody("application/json");
        _body.Push("[1,");
        Task<HttpResponseMessage> sending = SendAsync();

        // Act
        _body.Drop();

        // Assert
        await Should.ThrowAsync<HttpRequestException>(() => sending.WaitAsync(Patience, Xunit.TestContext.Current.CancellationToken));
        _body.IsClosed.ShouldBeTrue();
    }

    [Fact]
    public async Task ReturnsAnEventStreamAtItsHeaders_AndNeverCutsIt()
    {
        // Arrange
        AnswerWithBody("text/event-stream");
        using HttpResponseMessage response = await SendAsync().WaitAsync(Patience, Xunit.TestContext.Current.CancellationToken);
        await using Stream stream = await response.Content.ReadAsStreamAsync(Xunit.TestContext.Current.CancellationToken);
        byte[] buffer = new byte[64];
        Task<int> reading = stream.ReadAsync(buffer, Xunit.TestContext.Current.CancellationToken).AsTask();

        // Act
        _time.Advance(Limit * 10);
        _body.Push("data: late\n\n");

        // Assert
        int count = await reading.WaitAsync(Patience, Xunit.TestContext.Current.CancellationToken);
        Encoding.UTF8.GetString(buffer, 0, count).ShouldBe("data: late\n\n");
    }

    [Fact]
    public async Task ThrowsOperationCanceledException_WhenTheCallerCancelsBeforeTheHeaders()
    {
        // Arrange
        _api.Answer = NeverAnswer;
        Task<HttpResponseMessage> sending = SendAsync();

        // Act
        await _caller.CancelAsync();

        // Assert
        await Should.ThrowAsync<OperationCanceledException>(() => sending.WaitAsync(Patience, Xunit.TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ThrowsOperationCanceledException_AndClosesTheResponse_WhenTheCallerCancelsDuringTheBody()
    {
        // Arrange
        AnswerWithBody("application/json");
        _body.Push("[1,");
        Task<HttpResponseMessage> sending = SendAsync();

        // Act
        await _caller.CancelAsync();

        // Assert
        await Should.ThrowAsync<OperationCanceledException>(() => sending.WaitAsync(Patience, Xunit.TestContext.Current.CancellationToken));
        _body.IsClosed.ShouldBeTrue();
    }

    [Fact]
    public async Task ThrowsOperationCanceledException_WhenTheLimitPassesAfterTheCallerHasCancelled()
    {
        // Arrange
        TaskCompletionSource<HttpResponseMessage> answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _api.Answer = _ => answer.Task;
        Task<HttpResponseMessage> sending = SendAsync();
        await _caller.CancelAsync();

        // Act
        _time.Advance(Limit);
        answer.SetCanceled(_caller.Token);

        // Assert
        await Should.ThrowAsync<OperationCanceledException>(() => sending.WaitAsync(Patience, Xunit.TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ReturnsAnAnswerWhoseBodyCanBeRead_AlsoAfterTheLimit()
    {
        // Arrange
        AnswerWithBody("application/json");
        Task<HttpResponseMessage> sending = SendAsync();
        _body.Push("[1,2]");
        _body.End();
        using HttpResponseMessage response = await sending.WaitAsync(Patience, Xunit.TestContext.Current.CancellationToken);

        // Act
        _time.Advance(Limit);

        // Assert
        string body = await response.Content.ReadAsStringAsync(Xunit.TestContext.Current.CancellationToken);
        body.ShouldBe("[1,2]");
    }

    private static async Task<HttpResponseMessage> NeverAnswer(CancellationToken cancellationToken)
    {
        await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        throw new System.Diagnostics.UnreachableException();
    }

    private void AnswerWithBody(string contentType)
    {
        _content.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        _api.Answer = _ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = _content });
    }

    private Task<HttpResponseMessage> SendAsync() => _invoker.SendAsync(_request, _caller.Token);

    private sealed class StubApi : HttpMessageHandler
    {
        internal Func<CancellationToken, Task<HttpResponseMessage>> Answer { get; set; } = NeverAnswer;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Answer(cancellationToken);
    }
}
