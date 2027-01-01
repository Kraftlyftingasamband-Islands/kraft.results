using System.Net;

using Shouldly;

namespace KRAFT.Results.Web.E2ETests.Features.HealthChecks;

public sealed class HealthCheckTests(PlaywrightFixture fixture)
{
    private readonly PlaywrightFixture _fixture = fixture;

    [Fact]
    public async Task HealthCheck_ReturnsHealthy()
    {
        // Arrange
#pragma warning disable CA5400 // Cert revocation check not needed in E2E tests
        using HttpClientHandler handler = new()
        {
            AllowAutoRedirect = false,
            ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator,
        };
        using HttpClient client = new(handler, disposeHandler: false);
#pragma warning restore CA5400

        // Act
        using HttpResponseMessage response = await client.GetAsync(new Uri($"{_fixture.BaseUrl}/healthz"), TestContext.Current.CancellationToken);
        string body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        body.ShouldBe("Healthy");
    }
}
