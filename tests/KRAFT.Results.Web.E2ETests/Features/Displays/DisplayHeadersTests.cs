using KRAFT.Results.Tests.Shared;

using Shouldly;

namespace KRAFT.Results.Web.E2ETests.Features.Displays;

// A display's link holds its key: the page keeps it out of search engines and out of the Referer of its requests.
public sealed class DisplayHeadersTests(PlaywrightFixture fixture)
{
    private readonly PlaywrightFixture _fixture = fixture;

    [Fact]
    public async Task DisplayPage_SendsNoindexAndNoReferrer()
    {
        // Act
        using HttpResponseMessage response = await GetAsync("/displays/unknownkey/audience");

        // Assert
        response.Headers.GetValues("X-Robots-Tag").ShouldBe(["noindex"]);
        response.Headers.GetValues("Referrer-Policy").ShouldBe(["no-referrer"]);
        string html = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        html.ShouldContain("<meta name=\"robots\" content=\"noindex\"");
    }

    [Fact]
    public async Task MeetPage_SendsNeitherHeader()
    {
        // Act
        using HttpResponseMessage response = await GetAsync($"/meets/{TestSeedConstants.Meet.Slug}");

        // Assert
        response.Headers.Contains("X-Robots-Tag").ShouldBeFalse();
        response.Headers.Contains("Referrer-Policy").ShouldBeFalse();
    }

    private async Task<HttpResponseMessage> GetAsync(string path)
    {
#pragma warning disable CA5400 // Cert revocation check not needed in E2E tests
        using HttpClientHandler handler = new()
        {
            ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator,
        };
        using HttpClient client = new(handler);
#pragma warning restore CA5400

        HttpResponseMessage response = await client.GetAsync(new Uri($"{_fixture.BaseUrl}{path}"), TestContext.Current.CancellationToken);
        await response.Content.LoadIntoBufferAsync(TestContext.Current.CancellationToken);
        return response;
    }
}
