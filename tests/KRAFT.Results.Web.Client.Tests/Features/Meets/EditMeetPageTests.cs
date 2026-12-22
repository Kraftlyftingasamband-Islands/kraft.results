using System.Net;
using System.Net.Http.Json;

using Bunit;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Web.Client.Features.Meets;

using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Meets;

public sealed class EditMeetPageTests : IDisposable
{
    private static readonly string[] TeamSwitchSelectors = ["#is-in-team-competition", "#show-team-points"];

    private readonly BunitContext _context = new();
    private UpdateMeetCommand? _sentCommand;

    [Fact]
    public void ShowsLoadingSpinner_WhenDataIsBeingFetched()
    {
        // Arrange
        RegisterHttpClient(delay: true);

        // Act
        IRenderedComponent<EditMeetPage> cut = _context.Render<EditMeetPage>(
            p => p.Add(c => c.Slug, "test-meet"));

        // Assert
        cut.Find("[role='status']").ShouldNotBeNull();
        cut.Find(".visually-hidden").TextContent.ShouldBe("Sæki gögn...");
    }

    [Fact]
    public void ShowsNotFoundMessage_WhenMeetReturnsNull()
    {
        // Arrange
        RegisterNullMeetHttpClient();

        // Act
        IRenderedComponent<EditMeetPage> cut = _context.Render<EditMeetPage>(
            p => p.Add(c => c.Slug, "nonexistent"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("[role='alert']").ShouldNotBeNull();
            cut.Find("[role='alert']").TextContent.ShouldContain("fannst ekki");
        });
    }

    [Fact]
    public void ShowsErrorWithRetryButton_WhenHttpRequestFails()
    {
        // Arrange
        RegisterFailingHttpClient();

        // Act
        IRenderedComponent<EditMeetPage> cut = _context.Render<EditMeetPage>(
            p => p.Add(c => c.Slug, "test-meet"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("[role='alert']").ShouldNotBeNull();
            cut.Find(".retry-btn").ShouldNotBeNull();
        });
    }

    [Fact]
    public void ShowsMeetForm_WhenLoaded()
    {
        // Arrange
        RegisterHttpClient();

        // Act
        IRenderedComponent<EditMeetPage> cut = _context.Render<EditMeetPage>(
            p => p.Add(c => c.Slug, "test-meet"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("form").ShouldNotBeNull();
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ShowsStoredIsInternational_WhenLoaded(bool isInternational)
    {
        // Arrange
        RegisterHttpClient(isInternational: isInternational);

        // Act
        IRenderedComponent<EditMeetPage> cut = _context.Render<EditMeetPage>(
            p => p.Add(c => c.Slug, "test-meet"));

        // Assert
        cut.WaitForAssertion(() =>
            cut.Find("#is-international").GetAttribute("aria-checked").ShouldBe(isInternational ? "true" : "false"));
    }

    [Fact]
    public void KeepsStoredIsInternational_WhenSaved()
    {
        // Arrange
        RegisterHttpClient(isInternational: true);
        IRenderedComponent<EditMeetPage> cut = _context.Render<EditMeetPage>(
            p => p.Add(c => c.Slug, "test-meet"));
        cut.WaitForElement("form");

        // Act
        cut.Find("form").Submit();

        // Assert
        cut.WaitForAssertion(() =>
        {
            _sentCommand.ShouldNotBeNull();
            _sentCommand.IsInternational.ShouldBeTrue();
        });
    }

    [Fact]
    public void LocksTeamSwitches_WhenStoredMeetIsInternational()
    {
        // Arrange
        RegisterHttpClient(isInternational: true);

        // Act
        IRenderedComponent<EditMeetPage> cut = _context.Render<EditMeetPage>(
            p => p.Add(c => c.Slug, "test-meet"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            foreach (string switchSelector in TeamSwitchSelectors)
            {
                AngleSharp.Dom.IElement toggle = cut.Find(switchSelector);
                toggle.HasAttribute("disabled").ShouldBeTrue();
                cut.Find($"#{toggle.GetAttribute("aria-describedby")}").TextContent.ShouldBe("Á ekki við um alþjóðleg mót");
            }
        });
    }

    [Fact]
    public void KeepsStoredTeamSettingsOff_WhenCauseIsUndone()
    {
        // Arrange
        RegisterHttpClient(isInternational: true);
        IRenderedComponent<EditMeetPage> cut = _context.Render<EditMeetPage>(
            p => p.Add(c => c.Slug, "test-meet"));
        cut.WaitForElement("form");

        // Act
        cut.Find("#is-international").Click();

        // Assert
        foreach (string switchSelector in TeamSwitchSelectors)
        {
            AngleSharp.Dom.IElement toggle = cut.Find(switchSelector);
            toggle.GetAttribute("aria-checked").ShouldBe("false");
            toggle.HasAttribute("disabled").ShouldBeFalse();
        }
    }

    [Fact]
    public void RestoresStoredTeamSettings_WhenInternationalIsSwitchedOnAndOff()
    {
        // Arrange
        RegisterHttpClient(teamSettingsOn: true);
        IRenderedComponent<EditMeetPage> cut = _context.Render<EditMeetPage>(
            p => p.Add(c => c.Slug, "test-meet"));
        cut.WaitForElement("form");
        cut.Find("#is-international").Click();

        // Act
        cut.Find("#is-international").Click();

        // Assert
        cut.Find("#is-in-team-competition").GetAttribute("aria-checked").ShouldBe("true");
        cut.Find("#show-team-points").GetAttribute("aria-checked").ShouldBe("true");
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void RegisterHttpClient(bool delay = false, bool isInternational = false, bool teamSettingsOn = false)
    {
        EditMeetPageMockHandler handler = new(delay, isInternational, teamSettingsOn, command => _sentCommand = command);
        HttpClient httpClient = new(handler) { BaseAddress = new Uri("http://localhost") };
        _context.Services.AddSingleton(httpClient);
        _context.AddAuthorization();
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void RegisterNullMeetHttpClient()
    {
        NullMeetHttpMessageHandler handler = new();
        HttpClient httpClient = new(handler) { BaseAddress = new Uri("http://localhost") };
        _context.Services.AddSingleton(httpClient);
        _context.AddAuthorization();
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void RegisterFailingHttpClient()
    {
        FailingHttpMessageHandler handler = new();
        HttpClient httpClient = new(handler) { BaseAddress = new Uri("http://localhost") };
        _context.Services.AddSingleton(httpClient);
        _context.AddAuthorization();
    }

    private sealed class EditMeetPageMockHandler(bool delay = false, bool isInternational = false, bool teamSettingsOn = false, Action<UpdateMeetCommand>? onPut = null) : HttpMessageHandler
    {
        private readonly MeetDetails _meet = new(
            MeetId: 1,
            Title: "Test Meet",
            Slug: "test-meet",
            Location: "Reykjavik",
            Text: string.Empty,
            StartDate: new DateOnly(2024, 1, 1),
            EndDate: null,
            Type: "Powerlifting",
            MeetTypeId: 1,
            ResultMode: "Open",
            CalculatePlaces: true,
            IsInTeamCompetition: teamSettingsOn,
            ShowWilks: false,
            ShowTeams: false,
            ShowBodyWeight: false,
            PublishedInCalendar: false,
            PublishedResults: false,
            RecordsPossible: false,
            IsClassic: false,
            ShowTeamPoints: teamSettingsOn,
            Disciplines: [],
            PhotoCount: 0,
            IsUpcoming: false,
            IsInternational: isInternational);

        private readonly List<MeetTypeSummary> _meetTypes =
        [
            new(1, "Powerlifting", "Styrktarþraut", ["Squat", "Bench", "Deadlift"]),
        ];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (delay)
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }

            string path = request.RequestUri?.AbsolutePath ?? string.Empty;

            if (request.Method == HttpMethod.Put)
            {
                onPut?.Invoke((await request.Content!.ReadFromJsonAsync<UpdateMeetCommand>(cancellationToken))!);
                return new HttpResponseMessage(HttpStatusCode.OK);
            }

            if (path.StartsWith("/meets/types", StringComparison.OrdinalIgnoreCase))
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(_meetTypes),
                };
            }

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(_meet),
            };
        }
    }

    private sealed class NullMeetHttpMessageHandler : HttpMessageHandler
    {
        private readonly List<MeetTypeSummary> _meetTypes =
        [
            new(1, "Powerlifting", "Styrktarþraut", ["Squat", "Bench", "Deadlift"]),
        ];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string path = request.RequestUri?.AbsolutePath ?? string.Empty;

            if (path.StartsWith("/meets/types", StringComparison.OrdinalIgnoreCase))
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(_meetTypes),
                });
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("null", System.Text.Encoding.UTF8, "application/json"),
            });
        }
    }
}
