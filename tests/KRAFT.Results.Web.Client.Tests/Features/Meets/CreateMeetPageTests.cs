using System.Net;
using System.Net.Http.Json;

using AngleSharp.Dom;

using Bunit;

using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Web.Client.Features.Meets;

using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Meets;

public sealed class CreateMeetPageTests : IDisposable
{
    private readonly BunitContext _context = new();
    private CreateMeetCommand? _sentCommand;

    [Fact]
    public void ShowsInternationalSwitchOff_OutsidePublicationGroup()
    {
        // Arrange
        RegisterHttpClient();

        // Act
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();

        // Assert
        IElement toggle = cut.Find("#is-international");
        toggle.GetAttribute("aria-checked").ShouldBe("false");
        toggle.GetAttribute("aria-label").ShouldBe("Alþjóðlegt mót");
        toggle.Closest("fieldset")!.QuerySelector("legend")!.TextContent.ShouldNotBe("Birtingarstaða");
    }

    [Fact]
    public void SendsIsInternational_WhenSwitchedOn()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        cut.Find("#title").Change("Norðurlandamót");
        cut.Find("#start-date").Change("2025-06-15");

        // Act
        cut.Find("#is-international").Click();
        cut.Find("form").Submit();

        // Assert
        cut.WaitForAssertion(() =>
        {
            _sentCommand.ShouldNotBeNull();
            _sentCommand.IsInternational.ShouldBeTrue();
        });
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void RegisterHttpClient()
    {
        CreateMeetPageMockHandler handler = new(command => _sentCommand = command);
        HttpClient httpClient = new(handler) { BaseAddress = new Uri("http://localhost") };
        _context.Services.AddSingleton(httpClient);
        _context.AddAuthorization();
    }

    private sealed class CreateMeetPageMockHandler(Action<CreateMeetCommand> onPost) : HttpMessageHandler
    {
        private readonly List<MeetTypeSummary> _meetTypes =
        [
            new(1, "Powerlifting", "Styrktarþraut", ["Squat", "Bench", "Deadlift"]),
        ];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Method == HttpMethod.Post)
            {
                onPost((await request.Content!.ReadFromJsonAsync<CreateMeetCommand>(cancellationToken))!);
                return new HttpResponseMessage(HttpStatusCode.Created);
            }

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(_meetTypes),
            };
        }
    }
}
