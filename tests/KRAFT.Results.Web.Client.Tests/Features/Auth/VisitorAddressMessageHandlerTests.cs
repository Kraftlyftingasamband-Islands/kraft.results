using KRAFT.Results.Web.Client.Features.Auth;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Auth;

public sealed class VisitorAddressMessageHandlerTests : IDisposable
{
    private const string ForwardedForHeader = "X-Forwarded-For";

    private readonly VisitorAddress _visitorAddress = new();
    private readonly RecordingHandler _recorder = new();
    private readonly VisitorAddressMessageHandler _handler;

    public VisitorAddressMessageHandlerTests()
    {
        _handler = new VisitorAddressMessageHandler(_visitorAddress) { InnerHandler = _recorder };
    }

    public void Dispose()
    {
        _handler.Dispose();
        _recorder.Dispose();
    }

    [Fact]
    public async Task SendsVisitorAddressAsForwardedFor_WhenAddressIsKnown()
    {
        // Arrange
        _visitorAddress.Value = "203.0.113.7";
        using HttpClient client = CreateClient();

        // Act
        using HttpResponseMessage response = await client.PostAsync("/users/login", null, Xunit.TestContext.Current.CancellationToken);

        // Assert
        _recorder.ForwardedFor.ShouldBe(["203.0.113.7"]);
    }

    [Fact]
    public async Task ReplacesForwardedForSetByCaller_WhenAddressIsKnown()
    {
        // Arrange
        _visitorAddress.Value = "203.0.113.7";
        using HttpClient client = CreateClient();
        using HttpRequestMessage request = new(HttpMethod.Post, "/users/login");
        request.Headers.Add(ForwardedForHeader, "198.51.100.1");

        // Act
        using HttpResponseMessage response = await client.SendAsync(request, Xunit.TestContext.Current.CancellationToken);

        // Assert
        _recorder.ForwardedFor.ShouldBe(["203.0.113.7"]);
    }

    [Fact]
    public async Task SendsNoForwardedFor_WhenAddressIsUnknown()
    {
        // Arrange
        using HttpClient client = CreateClient();

        // Act
        using HttpResponseMessage response = await client.PostAsync("/users/login", null, Xunit.TestContext.Current.CancellationToken);

        // Assert
        _recorder.ForwardedFor.ShouldBeNull();
    }

    private HttpClient CreateClient() =>
        new(_handler, disposeHandler: false) { BaseAddress = new Uri("https://api.example.test/") };

    private sealed class RecordingHandler : HttpMessageHandler
    {
        public string[]? ForwardedFor { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            ForwardedFor = request.Headers.TryGetValues(ForwardedForHeader, out IEnumerable<string>? values)
                ? [.. values]
                : null;

            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK));
        }
    }
}
