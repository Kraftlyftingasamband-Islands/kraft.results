using System.Net;
using System.Text.RegularExpressions;

using KRAFT.Results.Tests.Shared;

using Shouldly;

namespace KRAFT.Results.Web.E2ETests.Features.LinkPreviews;

// Link previews and search engines read the first HTML response without running JavaScript.
public sealed partial class LinkPreviewTagsTests(PlaywrightFixture fixture)
{
    private const string SiteLogoPath = "/images/kraft-logo.png";

    private readonly PlaywrightFixture _fixture = fixture;

    [Fact]
    public async Task MeetPage_HasDescriptionAndOpenGraphTags_InTheFirstHtml()
    {
        // Arrange
        string path = $"/meets/{TestSeedConstants.Meet.Slug}";

        // Act
        string html = await GetHtmlAsync(path);

        // Assert
        Name(html, "description").ShouldBe($"15.03.{TestSeedConstants.Meet.Year}");
        Property(html, "og:title").ShouldBe(TestSeedConstants.Meet.Title);
        Property(html, "og:description").ShouldBe($"15.03.{TestSeedConstants.Meet.Year}");
        Property(html, "og:type").ShouldBe("website");
        Property(html, "og:url").ShouldBe(AbsoluteUrl(path));
        Property(html, "og:image").ShouldBe(AbsoluteUrl(SiteLogoPath));
    }

    [Fact]
    public async Task AthletePage_HasDescriptionAndOpenGraphTags_InTheFirstHtml()
    {
        // Arrange
        string path = $"/athletes/{TestSeedConstants.Athlete.Slug}";

        // Act
        string html = await GetHtmlAsync(path);

        // Assert
        Name(html, "description").ShouldBe($"Keppandi í kraftlyftingum, {TestSeedConstants.Club.Title}.");
        Property(html, "og:title").ShouldBe($"{TestSeedConstants.Athlete.FirstName} {TestSeedConstants.Athlete.LastName}");
        Property(html, "og:description").ShouldBe($"Keppandi í kraftlyftingum, {TestSeedConstants.Club.Title}.");
        Property(html, "og:type").ShouldBe("website");
        Property(html, "og:url").ShouldBe(AbsoluteUrl(path));
        Property(html, "og:image").ShouldBe(AbsoluteUrl(SiteLogoPath));
    }

    [Fact]
    public async Task ClubPage_HasDescriptionAndOpenGraphTags_InTheFirstHtml()
    {
        // Arrange
        string path = $"/teams/{TestSeedConstants.Club.Slug}";

        // Act
        string html = await GetHtmlAsync(path);

        // Assert
        Name(html, "description").ShouldBe(TestSeedConstants.Club.TitleFull);
        Property(html, "og:title").ShouldBe(TestSeedConstants.Club.TitleFull);
        Property(html, "og:description").ShouldBe(TestSeedConstants.Club.TitleFull);
        Property(html, "og:type").ShouldBe("website");
        Property(html, "og:url").ShouldBe(AbsoluteUrl(path));
        Property(html, "og:image").ShouldBe(AbsoluteUrl(SiteLogoPath));
    }

    [Fact]
    public async Task UnpublishedMeetPage_HasNoDescriptionOrOpenGraphTags()
    {
        // Arrange
        string path = $"/meets/{TestDataSeeder.UnpublishedMeetSlug}";

        // Act
        string html = await GetHtmlAsync(path);

        // Assert
        WebUtility.HtmlDecode(html).ShouldContain("Úrslit hafa ekki verið birt.");
        MetaTag().IsMatch(html).ShouldBeFalse();
    }

    [Fact]
    public async Task UnknownMeetPage_HasNoDescriptionOrOpenGraphTags()
    {
        // Arrange
        string path = "/meets/no-such-meet-1999";

        // Act
        string html = await GetHtmlAsync(path);

        // Assert
        html.ShouldContain("class=\"data-loader-status\"");
        MetaTag().IsMatch(html).ShouldBeFalse();
    }

    [Theory]
    [InlineData($"/meets/{TestSeedConstants.Meet.Slug}", TestSeedConstants.Meet.Title)]
    [InlineData("/meets/no-such-meet-1999", "KRAFT Results")]
    public async Task MeetPage_HasOneTitle_InTheHeadOfTheFirstHtml(string path, string expected)
    {
        // Act
        string html = await GetHtmlAsync(path);

        // Assert
        Titles(html).ShouldBe([expected]);
    }

    private static string? Name(string html, string name) => Content(html, "name", name);

    private static string? Property(string html, string property) => Content(html, "property", property);

    private static string? Content(string html, string attribute, string value)
    {
        Match match = Regex.Match(
            html,
            $"<meta {attribute}=\"{Regex.Escape(value)}\" content=\"(?<content>[^\"]*)\"",
            RegexOptions.CultureInvariant,
            TimeSpan.FromSeconds(1));

        return match.Success ? WebUtility.HtmlDecode(match.Groups["content"].Value) : null;
    }

    [GeneratedRegex("<meta (name=\"description\"|property=\"og:)", RegexOptions.CultureInvariant)]
    private static partial Regex MetaTag();

    private static List<string> Titles(string html) =>
        TitleElement().Matches(Head().Match(html).Value)
            .Select(match => WebUtility.HtmlDecode(match.Groups["title"].Value))
            .ToList();

    [GeneratedRegex("<head[ >].*?</head>", RegexOptions.CultureInvariant | RegexOptions.Singleline)]
    private static partial Regex Head();

    [GeneratedRegex("<title>(?<title>.*?)</title>", RegexOptions.CultureInvariant | RegexOptions.Singleline)]
    private static partial Regex TitleElement();

    private string AbsoluteUrl(string path) => $"{_fixture.BaseUrl}{path}";

    private async Task<string> GetHtmlAsync(string path)
    {
#pragma warning disable CA5400 // Cert revocation check not needed in E2E tests
        using HttpClientHandler handler = new()
        {
            ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator,
        };
        using HttpClient client = new(handler);
#pragma warning restore CA5400

        using HttpResponseMessage response = await client.GetAsync(new Uri($"{_fixture.BaseUrl}{path}"));
        return await response.Content.ReadAsStringAsync();
    }
}
