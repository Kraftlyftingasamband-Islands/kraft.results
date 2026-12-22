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
    private const string InternationalReason = "Á ekki við um alþjóðleg mót";
    private const string CalcPlacesReason = "Krefst sjálfvirkra úrslita";

    private static readonly string[] TeamSwitchSelectors = ["#is-in-team-competition", "#show-team-points"];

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

    [Theory]
    [InlineData("#is-in-team-competition")]
    [InlineData("#show-team-points")]
    public void LocksTeamSwitchWithInternationalReason_WhenInternationalIsOn(string switchSelector)
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();

        // Act
        cut.Find("#is-international").Click();

        // Assert
        AssertLocked(cut, switchSelector, InternationalReason);
    }

    [Theory]
    [InlineData("#is-in-team-competition")]
    [InlineData("#show-team-points")]
    public void LocksTeamSwitchWithCalcPlacesReason_WhenCalcPlacesIsOff(string switchSelector)
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();

        // Act
        cut.Find("#calc-places").Click();

        // Assert
        AssertLocked(cut, switchSelector, CalcPlacesReason);
    }

    [Theory]
    [InlineData("#is-in-team-competition")]
    [InlineData("#show-team-points")]
    public void ShowsInternationalReason_WhenBothCausesApply(string switchSelector)
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();

        // Act
        cut.Find("#calc-places").Click();
        cut.Find("#is-international").Click();

        // Assert
        AssertLocked(cut, switchSelector, InternationalReason);
    }

    [Theory]
    [InlineData("#is-international")]
    [InlineData("#calc-places")]
    public void RestoresTeamSwitches_WhenCauseIsUndone(string causeSelector)
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        cut.Find("#is-in-team-competition").Click();
        cut.Find(causeSelector).Click();

        // Act
        cut.Find(causeSelector).Click();

        // Assert
        foreach (string switchSelector in TeamSwitchSelectors)
        {
            IElement toggle = cut.Find(switchSelector);
            toggle.GetAttribute("aria-checked").ShouldBe("true");
            toggle.HasAttribute("disabled").ShouldBeFalse();
            toggle.HasAttribute("aria-describedby").ShouldBeFalse();
        }

        cut.FindAll(".form-hint").ShouldBeEmpty();
    }

    [Theory]
    [InlineData("#is-international")]
    [InlineData("#calc-places")]
    public void SendsTeamSettingsAsFalse_WhenLocked(string causeSelector)
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        FillRequiredFields(cut);
        cut.Find("#is-in-team-competition").Click();

        // Act
        cut.Find(causeSelector).Click();
        cut.Find("form").Submit();

        // Assert
        cut.WaitForAssertion(() =>
        {
            _sentCommand.ShouldNotBeNull();
            _sentCommand.IsInTeamCompetition.ShouldBeFalse();
            _sentCommand.ShowTeamPoints.ShouldBeFalse();
        });
    }

    [Fact]
    public void SendsTeamSettings_WhenNotLocked()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        FillRequiredFields(cut);

        // Act
        cut.Find("#is-in-team-competition").Click();
        cut.Find("form").Submit();

        // Assert
        cut.WaitForAssertion(() =>
        {
            _sentCommand.ShouldNotBeNull();
            _sentCommand.IsInTeamCompetition.ShouldBeTrue();
            _sentCommand.ShowTeamPoints.ShouldBeTrue();
        });
    }

    [Fact]
    public void KeepsCalcPlaces_WhenInternationalIsSwitchedOn()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        FillRequiredFields(cut);

        // Act
        cut.Find("#is-international").Click();
        cut.Find("form").Submit();

        // Assert
        cut.Find("#calc-places").GetAttribute("aria-checked").ShouldBe("true");
        cut.WaitForAssertion(() =>
        {
            _sentCommand.ShouldNotBeNull();
            _sentCommand.CalcPlaces.ShouldBeTrue();
        });
    }

    [Fact]
    public void PlacesInternationalSwitchDirectlyAboveTeamCompetition()
    {
        // Arrange
        RegisterHttpClient();

        // Act
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();

        // Assert
        IElement internationalField = cut.Find("#is-international").Closest(".toggle-field")!;
        internationalField.NextElementSibling!.QuerySelector("#is-in-team-competition").ShouldNotBeNull();
    }

    [Fact]
    public void OffersNoBodyWeightSwitch()
    {
        // Arrange
        RegisterHttpClient();

        // Act
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();

        // Assert
        string[] labels = [.. cut.FindAll(".toggle-label").Select(l => l.TextContent.Trim())];
        labels.ShouldContain("Liðakeppni");
        labels.ShouldNotContain("Líkamsþyngd");
    }

    [Fact]
    public void OffersNoLifterTeamSwitch()
    {
        // Arrange
        RegisterHttpClient();

        // Act
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();

        // Assert
        string[] labels = [.. cut.FindAll(".toggle-label").Select(l => l.TextContent.Trim())];
        labels.ShouldContain("Liðakeppni");
        labels.ShouldNotContain("Lið keppanda");
    }

    [Fact]
    public void OffersNoIndividualPointsSwitch()
    {
        // Arrange
        RegisterHttpClient();

        // Act
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();

        // Assert
        string[] labels = [.. cut.FindAll(".toggle-label").Select(l => l.TextContent.Trim())];
        labels.ShouldContain("Liðakeppni");
        labels.ShouldNotContain("Einstaklingsstig");
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    private static void AssertLocked(IRenderedComponent<CreateMeetPage> cut, string switchSelector, string reason)
    {
        IElement toggle = cut.Find(switchSelector);
        toggle.GetAttribute("aria-checked").ShouldBe("false");
        toggle.HasAttribute("disabled").ShouldBeTrue();
        string? hintId = toggle.GetAttribute("aria-describedby");
        hintId.ShouldNotBeNull();
        cut.Find($"#{hintId}").TextContent.ShouldBe(reason);
    }

    private static void FillRequiredFields(IRenderedComponent<CreateMeetPage> cut)
    {
        cut.Find("#title").Change("Bikarmót");
        cut.Find("#start-date").Change("2025-06-15");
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
