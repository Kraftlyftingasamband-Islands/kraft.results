using System.Net;
using System.Net.Http.Json;

using AngleSharp.Dom;

using Bunit;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Web.Client.Features.Meets;

using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Meets;

public sealed class MeetDetailsPageTests : IDisposable
{
    private readonly BunitContext _context = new();

    [Fact]
    public void ShowsLoadingSpinner_WhenDataIsBeingFetched()
    {
        // Arrange
        RegisterHttpClient(delay: true);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = _context.Render<MeetDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "test-meet"));

        // Assert
        cut.Find("[role='status']").ShouldNotBeNull();
        cut.Find(".visually-hidden").TextContent.ShouldBe("Sæki mót...");
    }

    [Fact]
    public void ShowsNotFoundMessage_WhenMeetReturnsNull()
    {
        // Arrange
        RegisterNullMeetHttpClient();

        // Act
        IRenderedComponent<MeetDetailsPage> cut = _context.Render<MeetDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "nonexistent"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("[role='alert']").ShouldNotBeNull();
            cut.Find("[role='alert']").TextContent.ShouldContain("Mót");
            cut.Find("[role='alert']").TextContent.ShouldContain("fannst ekki");
        });
    }

    [Fact]
    public void ShowsErrorWithRetryButton_WhenHttpRequestFails()
    {
        // Arrange
        RegisterFailingHttpClient();

        // Act
        IRenderedComponent<MeetDetailsPage> cut = _context.Render<MeetDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "test-meet"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("[role='alert']").ShouldNotBeNull();
            cut.Find(".retry-btn").ShouldNotBeNull();
        });
    }

    [Fact]
    public void ShowsMeetTitle_WhenLoaded()
    {
        // Arrange
        RegisterHttpClient();

        // Act
        IRenderedComponent<MeetDetailsPage> cut = _context.Render<MeetDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "test-meet"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("h1").TextContent.ShouldBe("Test Meet");
        });
    }

    [Fact]
    public void DoesNotShowIpfPointLeaders_WhenNoIpfPointsPresent()
    {
        // Arrange
        List<MeetParticipation> participations = [MakeParticipation(ipfPoints: 0m)];
        RegisterHttpClient(participations: participations, calculatePlaces: true);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = _context.Render<MeetDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "test-meet"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.FindAll("#stigahaestu").Count.ShouldBe(0);
        });
    }

    [Fact]
    public void ShowsIpfPointLeaders_WhenCalculatePlacesAndIpfPointsPresent()
    {
        // Arrange
        List<MeetParticipation> participations = [MakeParticipation(ipfPoints: 450.5m)];
        RegisterHttpClient(participations: participations, calculatePlaces: true);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = _context.Render<MeetDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "test-meet"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("#stigahaestu").ShouldNotBeNull();
        });
    }

    [Fact]
    public void ShowsGoldMedalBadge_ForTopIpfPointLeader()
    {
        // Arrange
        List<MeetParticipation> participations = [MakeParticipation(ipfPoints: 450.5m)];
        RegisterHttpClient(participations: participations, calculatePlaces: true);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = _context.Render<MeetDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "test-meet"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find(".leader-medal .medal-badge--gold").TextContent.ShouldBe("1");
        });
    }

    [Fact]
    public void ShowsPhotoCountLink_WhenPhotoCountIsGreaterThanZero()
    {
        // Arrange
        RegisterHttpClient(photoCount: 42);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = _context.Render<MeetDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "test-meet"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            IElement link = cut.Find(".photo-count-link");
            link.TextContent.ShouldContain("42 myndir");
            link.GetAttribute("href").ShouldBe("/meets/test-meet/gallery");
        });
    }

    [Fact]
    public void HidesPhotoCountLink_WhenPhotoCountIsZero()
    {
        // Arrange
        RegisterHttpClient(photoCount: 0);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = _context.Render<MeetDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "test-meet"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.FindAll(".photo-count-link").Count.ShouldBe(0);
        });
    }

    [Fact]
    public void ShowsSingleDate_WhenEndDateIsNull()
    {
        // Arrange
        RegisterHttpClient();

        // Act
        IRenderedComponent<MeetDetailsPage> cut = _context.Render<MeetDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "test-meet"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            string paragraphText = cut.Find("p").TextContent;
            paragraphText.ShouldContain("15.03.2024");
            paragraphText.ShouldNotContain(" - ");
        });
    }

    [Fact]
    public void ShowsDateRange_WhenEndDateIsDifferentFromStartDate()
    {
        // Arrange
        RegisterHttpClient(
            startDate: new DateOnly(2024, 3, 15),
            endDate: new DateOnly(2024, 3, 16));

        // Act
        IRenderedComponent<MeetDetailsPage> cut = _context.Render<MeetDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "test-meet"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            string paragraphText = cut.Find("p").TextContent;
            paragraphText.ShouldContain("15.03.2024 - 16.03.2024");
        });
    }

    [Fact]
    public void ShowsResultsEntryLinkToEntryPage_WhenAdmin()
    {
        // Arrange
        RegisterHttpClient();
        _context.AddAuthorization().SetRoles("Admin");

        // Act
        IRenderedComponent<MeetDetailsPage> cut = _context.Render<MeetDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "test-meet"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            IElement link = cut.Find(".admin-actions a[aria-label='Skrá úrslit']");
            link.TextContent.Trim().ShouldBe("Skrá úrslit");
            link.GetAttribute("href").ShouldBe("/meets/test-meet/results");
        });
    }

    [Fact]
    public void RendersNoResultEntryControls_WhenAdmin()
    {
        // Arrange
        List<MeetParticipation> participations =
        [
            MakeParticipation(attempts: [new MeetAttempt(Discipline.Squat, 1, 200m, true, false)]),
        ];
        RegisterHttpClient(participations: participations);
        _context.AddAuthorization().SetRoles("Admin");

        // Act
        IRenderedComponent<MeetDetailsPage> cut = _context.Render<MeetDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "test-meet"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find(".p-card").ShouldNotBeNull();
            cut.FindAll(".add-participant-form").Count.ShouldBe(0);
            cut.FindAll("button.btn-edit-weight").Count.ShouldBe(0);
            cut.FindAll("button.btn-remove-participant").Count.ShouldBe(0);
            cut.FindAll("button.pill-clickable").Count.ShouldBe(0);
            cut.FindAll("input.inline-attempt-input").Count.ShouldBe(0);
        });
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    private static MeetParticipation MakeParticipation(decimal ipfPoints = 0m, IEnumerable<MeetAttempt>? attempts = null) =>
        new(
            ParticipationId: 1,
            MeetId: 1,
            Rank: 1,
            Athlete: "Jón Jónsson",
            AthleteSlug: "jon-jonsson",
            Gender: "M",
            YearOfBirth: 1990,
            AgeCategory: "Open",
            AgeCategorySlug: "open",
            WeightCategory: "83",
            Club: string.Empty,
            ClubSlug: string.Empty,
            ClubLogoImageFilename: null,
            BodyWeight: 82.5m,
            Total: 600m,
            IpfPoints: ipfPoints,
            Disqualified: false,
            Attempts: attempts ?? []);

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void RegisterHttpClient(
        List<MeetParticipation>? participations = null,
        bool calculatePlaces = false,
        bool delay = false,
        int photoCount = 0,
        DateOnly? startDate = null,
        DateOnly? endDate = null)
    {
        MeetDetailsPageMockHandler handler = new(
            participations ?? [],
            calculatePlaces,
            delay,
            photoCount,
            startDate,
            endDate);

        HttpClient httpClient = new(handler) { BaseAddress = new Uri("http://localhost") };
        _context.Services.AddSingleton(httpClient);
        _context.AddAuthorization();
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void RegisterNullMeetHttpClient()
    {
        NullMeetHttpMessageHandler handler = new();
        HttpClient httpClient = new(handler) { BaseAddress = new Uri("http://localhost") };
        _context.Services.AddSingleton(httpClient);
        _context.AddAuthorization();
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void RegisterFailingHttpClient()
    {
        FailingMeetHttpMessageHandler handler = new();
        HttpClient httpClient = new(handler) { BaseAddress = new Uri("http://localhost") };
        _context.Services.AddSingleton(httpClient);
        _context.AddAuthorization();
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
    }

    private sealed class NullMeetHttpMessageHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("null", System.Text.Encoding.UTF8, "application/json"),
            });
        }
    }

    private sealed class FailingMeetHttpMessageHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            throw new HttpRequestException("Server error");
        }
    }
}
