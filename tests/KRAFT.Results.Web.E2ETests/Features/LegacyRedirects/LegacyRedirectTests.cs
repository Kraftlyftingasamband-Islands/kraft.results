using System.Net;

using Shouldly;

namespace KRAFT.Results.Web.E2ETests.Features.LegacyRedirects;

// Links from clubs, news sites and search engines still point at the addresses results.kraft.is used.
public sealed class LegacyRedirectTests(PlaywrightFixture fixture)
{
    private readonly PlaywrightFixture _fixture = fixture;

    [Theory]
    [InlineData("/meet/rmi-2024", "/meets/rmi-2024")]
    [InlineData("/lifter/jon-jonsson", "/athletes/jon-jonsson")]
    [InlineData("/lifters", "/athletes")]
    [InlineData("/club/breidablik", "/teams/breidablik")]
    [InlineData("/clubs", "/teams")]
    [InlineData("/teamcompetition/2024", "/team-competition/2024")]
    [InlineData("/logon", "/login")]
    [InlineData("/ranking/classic/total/2025", "/rankings?year=2025")]
    [InlineData("/ranking/classic/squat/2025", "/rankings?discipline=squat&year=2025")]
    [InlineData("/ranking/classic/benchpress/2025", "/rankings?discipline=bench&year=2025")]
    [InlineData("/ranking/classic/deadlift/2025", "/rankings?discipline=deadlift&year=2025")]
    [InlineData("/ranking/equipped/total/2024", "/rankings?year=2024&equipmentType=equipped")]
    [InlineData("/ranking/equipped/squat/2024", "/rankings?discipline=squat&year=2024&equipmentType=equipped")]
    [InlineData("/ranking/equipped/benchpress/2024", "/rankings?discipline=bench&year=2024&equipmentType=equipped")]
    [InlineData("/ranking/equipped/deadlift/2024", "/rankings?discipline=deadlift&year=2024&equipmentType=equipped")]
    [InlineData("/ranking/classic/total/2025/m", "/rankings?year=2025&gender=m")]
    [InlineData("/ranking/classic/benchpress/2025/f", "/rankings?discipline=bench&year=2025&gender=f")]
    [InlineData("/ranking/equipped/deadlift/2023/f", "/rankings?discipline=deadlift&year=2023&equipmentType=equipped&gender=f")]
    [InlineData("/ranking/equipped/total/2023/m", "/rankings?year=2023&equipmentType=equipped&gender=m")]
    [InlineData("/records/men/Subjunior", "/records/m/subjunior?equipmentType=equipped")]
    [InlineData("/records/men/junior", "/records/m/junior?equipmentType=equipped")]
    [InlineData("/records/women/open", "/records/f/open?equipmentType=equipped")]
    [InlineData("/records/women/masters1", "/records/f/masters1?equipmentType=equipped")]
    [InlineData("/records/men/masters2", "/records/m/masters2?equipmentType=equipped")]
    [InlineData("/records/women/masters3", "/records/f/masters3?equipmentType=equipped")]
    [InlineData("/records/men/masters4", "/records/m/masters4?equipmentType=equipped")]
    [InlineData("/records/classic", "/records")]
    [InlineData("/records/classic/men/open", "/records/m/open")]
    [InlineData("/records/classic/women/Subjunior", "/records/f/subjunior")]
    [InlineData("/records/classic/men/masters4", "/records/m/masters4")]
    [InlineData("/oldrecords/1", "/records?era=fyrir-isi")]
    [InlineData("/oldrecords/2", "/records?era=isi-gamalt")]
    [InlineData("/ranking/classic/Total/2025", "/rankings?year=2025")]
    [InlineData("/Ranking/EQUIPPED/BenchPress/2025/F", "/rankings?discipline=bench&year=2025&equipmentType=equipped&gender=f")]
    [InlineData("/MEET/rmi-2024", "/meets/rmi-2024")]
    [InlineData("/Lifters", "/athletes")]
    [InlineData("/Records/Classic/Women/Junior", "/records/f/junior")]
    [InlineData("/records/MEN/Open", "/records/m/open?equipmentType=equipped")]
    [InlineData("/OldRecords/1", "/records?era=fyrir-isi")]
    [InlineData("/LogOn", "/login")]
    [InlineData("/meet/rmi-2024/gallery", "/meets/rmi-2024/gallery")]
    [InlineData("/MEET/rmi-2024/Gallery", "/meets/rmi-2024/gallery")]
    [InlineData("/meet/a%3Fb%20%C3%BE/gallery", "/meets/a%3Fb%20%C3%BE/gallery")]
    [InlineData("/admin/TeamCompetition", "/team-competition")]
    [InlineData("/Admin/teamcompetition", "/team-competition")]
    public async Task OldPath_RedirectsPermanentlyToNewAddress(string oldPath, string expectedLocation)
    {
        // Act
        using HttpResponseMessage response = await GetWithoutRedirectAsync(oldPath);

        // Assert
        AssertPermanentRedirect(response, expectedLocation);
    }

    [Fact]
    public async Task OldPathWithQueryString_DropsTheOldQuery()
    {
        // Act
        using HttpResponseMessage response = await GetWithoutRedirectAsync("/lifter/jon-jonsson?page=2");

        // Assert
        AssertPermanentRedirect(response, "/athletes/jon-jonsson");
    }

    [Theory]
    [InlineData("/records/m/open")]
    [InlineData("/records/f/junior")]
    [InlineData("/records")]
    [InlineData("/rankings")]
    [InlineData("/meets")]
    [InlineData("/meets/2024")]
    public async Task NewPath_IsNotRedirected(string path)
    {
        // Act
        using HttpResponseMessage response = await GetWithoutRedirectAsync(path);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Headers.Location.ShouldBeNull();
    }

    [Theory]
    [InlineData("/faq")]
    [InlineData("/feedback")]
    [InlineData("/ranking/raw/total/2025")]
    [InlineData("/ranking/classic/snatch/2025")]
    [InlineData("/ranking/classic/total/latest")]
    [InlineData("/ranking/classic/total/2025/x")]
    [InlineData("/oldrecords/3")]
    [InlineData("/records/classic/men/children")]
    [InlineData("/meet/rmi-2024/other")]
    [InlineData("/meet/rmi-2024/gallery/1")]
    [InlineData("/admin")]
    [InlineData("/admin/other")]
    [InlineData("/admin/TeamCompetition/2024")]
    public async Task RetiredOrUnknownOldPath_ShowsNotFoundPage(string path)
    {
        // Act
        using HttpResponseMessage response = await GetWithoutRedirectAsync(path);
        string body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        response.Headers.Location.ShouldBeNull();
        WebUtility.HtmlDecode(body).ShouldContain("Síðan fannst ekki");
    }

    [Theory]
    [InlineData("/records/men/children")]
    [InlineData("/records/boys/open")]
    public async Task OldRecordPathWithUnknownValue_IsNotRedirected(string path)
    {
        // Act
        using HttpResponseMessage response = await GetWithoutRedirectAsync(path);

        // Assert
        response.Headers.Location.ShouldBeNull();
        ((int)response.StatusCode).ShouldNotBeInRange(300, 399);
    }

    private static void AssertPermanentRedirect(HttpResponseMessage response, string expectedLocation)
    {
        response.StatusCode.ShouldBeOneOf(HttpStatusCode.MovedPermanently, HttpStatusCode.PermanentRedirect);
        response.Headers.Location.ShouldNotBeNull().OriginalString.ShouldBe(expectedLocation);
    }

    private async Task<HttpResponseMessage> GetWithoutRedirectAsync(string path)
    {
#pragma warning disable CA5400 // Cert revocation check not needed in E2E tests
        using HttpClientHandler handler = new()
        {
            AllowAutoRedirect = false,
            ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator,
        };
        using HttpClient client = new(handler, disposeHandler: false);
#pragma warning restore CA5400

        HttpResponseMessage response = await client.GetAsync(new Uri($"{_fixture.BaseUrl}{path}"), TestContext.Current.CancellationToken);
        await response.Content.LoadIntoBufferAsync(TestContext.Current.CancellationToken);
        return response;
    }
}
