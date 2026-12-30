using System.Net;
using System.Net.Http.Json;

using AngleSharp.Dom;

using Bunit;

using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Web.Client.Features.Dashboard;

using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Dashboard;

public sealed class MeetsInProgressTests : IDisposable
{
    private static readonly DateOnly StartDate = new(2027, 3, 9);

    private readonly BunitContext _context = new();
    private readonly InProgressApi _api = new();
    private readonly HttpClient _client;

    public MeetsInProgressTests()
    {
        _client = new HttpClient(_api, disposeHandler: false) { BaseAddress = new Uri("https://api.example.com") };
        _context.Services.AddSingleton(_client);
    }

    public void Dispose()
    {
        _context.Dispose();
        _client.Dispose();
        _api.Dispose();
    }

    [Fact]
    public void ShowsTheHeadingAndTheTitleLinkedToTheMeetPage()
    {
        // Arrange
        SignIn("Admin");
        _api.Meets = [Meet("byrjendamot", MeetProgress.Ongoing, platforms: [1])];

        // Act
        IRenderedComponent<MeetsInProgress> cut = _context.Render<MeetsInProgress>();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".claim-row").Count.ShouldBe(1));
        cut.Find("h2").TextContent.ShouldBe("Mót í vinnslu");
        IElement title = cut.Find(".claim-row-title a");
        title.TextContent.ShouldBe("Mót byrjendamot");
        title.GetAttribute("href").ShouldBe("/meets/byrjendamot");
        _api.Requests.ShouldBe(["/meets/in-progress"]);
    }

    [Fact]
    public void ShowsADomesticMeetHeldToday_AsOngoing_WithWeighInAndEachPlatform()
    {
        // Arrange
        SignIn("MeetOperator");
        _api.Meets = [Meet("dagsins", MeetProgress.Ongoing, platforms: [1, 2])];

        // Act
        IRenderedComponent<MeetsInProgress> cut = _context.Render<MeetsInProgress>();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".claim-row").Count.ShouldBe(1));
        AssertPill(cut, "Í gangi", "claim-pill--count");
        Links(cut).ShouldBe(
        [
            ("Vigtun", "/meets/dagsins/weigh-in"),
            ("Pallur 1", "/meets/dagsins/platforms/1"),
            ("Pallur 2", "/meets/dagsins/platforms/2"),
        ]);
    }

    [Fact]
    public void ShowsADomesticMeetHeldTodayWithoutPlatforms_WithWeighInOnly()
    {
        // Arrange
        SignIn("MeetOperator");
        _api.Meets = [Meet("dagsins", MeetProgress.Ongoing)];

        // Act
        IRenderedComponent<MeetsInProgress> cut = _context.Render<MeetsInProgress>();

        // Assert
        cut.WaitForAssertion(() => Links(cut).ShouldBe([("Vigtun", "/meets/dagsins/weigh-in")]));
    }

    [Fact]
    public void ShowsTheRacksAfterTheWeighIn_WhenTheMeetHasRackSettings()
    {
        // Arrange
        SignIn("MeetOperator");
        _api.Meets = [Meet("dagsins", MeetProgress.Ongoing, platforms: [1], racks: true)];

        // Act
        IRenderedComponent<MeetsInProgress> cut = _context.Render<MeetsInProgress>();

        // Assert
        cut.WaitForAssertion(() => Links(cut).ShouldBe(
        [
            ("Vigtun", "/meets/dagsins/weigh-in"),
            ("Statíf", "/meets/dagsins/racks"),
            ("Pallur 1", "/meets/dagsins/platforms/1"),
        ]));
    }

    [Fact]
    public void ShowsAnInternationalMeetHeldToday_AsOngoing_WithResultsEntry()
    {
        // Arrange
        SignIn("Admin");
        _api.Meets = [Meet("althjodlegt", MeetProgress.Ongoing, international: true)];

        // Act
        IRenderedComponent<MeetsInProgress> cut = _context.Render<MeetsInProgress>();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".claim-row").Count.ShouldBe(1));
        AssertPill(cut, "Í gangi", "claim-pill--count");
        Links(cut).ShouldBe([("Skrá úrslit", "/meets/althjodlegt/results")]);
    }

    [Theory]
    [InlineData(MeetProgress.ResultsMissing, "Úrslit vantar")]
    [InlineData(MeetProgress.ResultsUnpublished, "Úrslit eru ekki birt")]
    public void ShowsAFinishedMeet_InTheWaitingColour_WithResultsEntry(MeetProgress status, string text)
    {
        // Arrange
        SignIn("Admin");
        _api.Meets = [Meet("lokid", status)];

        // Act
        IRenderedComponent<MeetsInProgress> cut = _context.Render<MeetsInProgress>();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".claim-row").Count.ShouldBe(1));
        AssertPill(cut, text, "claim-pill--waiting");
        Links(cut).ShouldBe([("Skrá úrslit", "/meets/lokid/results")]);
    }

    [Fact]
    public void ShowsAMeetWhoseRegistrationClosed_WithTheClosingDay_AndGroupsAndTimes()
    {
        // Arrange
        SignIn("MeetOperator");
        _api.Meets = [Meet("lokad", MeetProgress.RegistrationClosed)];

        // Act
        IRenderedComponent<MeetsInProgress> cut = _context.Render<MeetsInProgress>();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".claim-row").Count.ShouldBe(1));
        AssertPill(cut, "Skráningu lauk 16.02.2027", null);
        Links(cut).ShouldBe([("Holl og tímar", "/meets/lokad/prepare")]);
    }

    [Fact]
    public void ShowsAMeetOpenForRegistration_WithTheClosingDay_AndRegistrations()
    {
        // Arrange
        SignIn("Admin");
        _api.Meets = [Meet("opid", MeetProgress.RegistrationOpen)];

        // Act
        IRenderedComponent<MeetsInProgress> cut = _context.Render<MeetsInProgress>();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".claim-row").Count.ShouldBe(1));
        AssertPill(cut, "Skráning opin til 16.02.2027", null);
        Links(cut).ShouldBe([("Skráningar", "/meets/opid/registrations")]);
    }

    [Fact]
    public void ShowsTheDay_OfAOneDayMeet()
    {
        // Arrange
        SignIn("Admin");
        _api.Meets = [Meet("eins-dags", MeetProgress.Ongoing)];

        // Act
        IRenderedComponent<MeetsInProgress> cut = _context.Render<MeetsInProgress>();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".in-progress-date").TextContent.ShouldBe("09.03.2027"));
    }

    [Fact]
    public void ShowsTheFirstAndLastDay_OfAMeetOfSeveralDays()
    {
        // Arrange
        SignIn("Admin");
        _api.Meets = [Meet("margra-daga", MeetProgress.Ongoing) with { EndDate = new DateOnly(2027, 3, 14) }];

        // Act
        IRenderedComponent<MeetsInProgress> cut = _context.Render<MeetsInProgress>();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".in-progress-date").TextContent.ShouldBe("09.03.2027 - 14.03.2027"));
    }

    [Fact]
    public void ShowsTheMeetsInTheAnswersOrder()
    {
        // Arrange
        SignIn("Admin");
        _api.Meets = [Meet("a", MeetProgress.Ongoing), Meet("b", MeetProgress.ResultsMissing), Meet("c", MeetProgress.RegistrationOpen)];

        // Act
        IRenderedComponent<MeetsInProgress> cut = _context.Render<MeetsInProgress>();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".claim-row-title a").Select(a => a.TextContent).ShouldBe(["Mót a", "Mót b", "Mót c"]));
    }

    [Fact]
    public void ShowsNothing_WhenTheListIsEmpty()
    {
        // Arrange
        SignIn("Admin");

        // Act
        IRenderedComponent<MeetsInProgress> cut = _context.Render<MeetsInProgress>();

        // Assert
        cut.WaitForAssertion(() => _api.Requests.Count.ShouldBe(1));
        cut.Markup.Trim().ShouldBeEmpty();
    }

    [Fact]
    public void ShowsNothing_WhenTheRequestFails()
    {
        // Arrange
        SignIn("Admin");
        _api.Meets = [Meet("a", MeetProgress.Ongoing)];
        _api.Status = HttpStatusCode.InternalServerError;

        // Act
        IRenderedComponent<MeetsInProgress> cut = _context.Render<MeetsInProgress>();

        // Assert
        cut.WaitForAssertion(() => _api.Requests.Count.ShouldBe(1));
        cut.Markup.Trim().ShouldBeEmpty();
    }

    [Fact]
    public void ShowsNothing_WhileTheAnswerLoads()
    {
        // Arrange
        SignIn("Admin");
        _api.Meets = [Meet("a", MeetProgress.Ongoing)];
        _api.Hold = true;

        // Act
        IRenderedComponent<MeetsInProgress> cut = _context.Render<MeetsInProgress>();

        // Assert
        cut.WaitForAssertion(() => _api.Requests.Count.ShouldBe(1));
        cut.Markup.Trim().ShouldBeEmpty();
    }

    [Fact]
    public void SendsNoRequest_ForAVisitor()
    {
        // Arrange
        _context.AddAuthorization();
        _api.Meets = [Meet("a", MeetProgress.Ongoing)];

        // Act
        IRenderedComponent<MeetsInProgress> cut = _context.Render<MeetsInProgress>();

        // Assert
        cut.Markup.Trim().ShouldBeEmpty();
        _api.Requests.ShouldBeEmpty();
    }

    [Fact]
    public void SendsNoRequest_ForAClubAdmin()
    {
        // Arrange
        _context.AddAuthorization().SetAuthorized("felagsstjori");
        _api.Meets = [Meet("a", MeetProgress.Ongoing)];

        // Act
        IRenderedComponent<MeetsInProgress> cut = _context.Render<MeetsInProgress>();

        // Assert
        cut.Markup.Trim().ShouldBeEmpty();
        _api.Requests.ShouldBeEmpty();
    }

    private static MeetInProgress Meet(string slug, MeetProgress status, IReadOnlyList<int>? platforms = null, bool international = false, bool racks = false) =>
        new(slug, $"Mót {slug}", StartDate, null, international, status, platforms ?? [], racks);

    private static IReadOnlyList<(string Label, string? Href)> Links(IRenderedComponent<MeetsInProgress> cut) =>
        [.. cut.FindAll(".claim-actions a.claim-btn").Select(a => (a.TextContent, a.GetAttribute("href")))];

    private static void AssertPill(IRenderedComponent<MeetsInProgress> cut, string text, string? colour)
    {
        IElement pill = cut.Find(".claim-row-meta .claim-pill");
        pill.TextContent.ShouldBe(text);
        string[] modifiers = [.. pill.ClassList.Where(c => c.StartsWith("claim-pill--", StringComparison.Ordinal))];
        modifiers.ShouldBe(colour is null ? [] : [colour]);
    }

    private void SignIn(string role) => _context.AddAuthorization().SetAuthorized("notandi").SetRoles(role);

    private sealed class InProgressApi : HttpMessageHandler
    {
        internal IReadOnlyList<MeetInProgress> Meets { get; set; } = [];

        internal HttpStatusCode Status { get; set; } = HttpStatusCode.OK;

        internal bool Hold { get; set; }

        internal List<string> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            lock (Requests)
            {
                Requests.Add(request.RequestUri!.AbsolutePath);
            }

            if (Hold)
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }

            return Status == HttpStatusCode.OK
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(Meets) }
                : new HttpResponseMessage(Status);
        }
    }
}
