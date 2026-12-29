using System.Net;
using System.Net.Http.Json;

using Bunit;

using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.Web.Client.Features.Displays;
using KRAFT.Results.Web.Client.Tests.Features.Meets.Live;

using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Displays;

public sealed class MeetDisplaysCardTests : IDisposable
{
    private const string Slug = LiveMeetHandler.Slug;

    private readonly BunitContext _context = new();
    private readonly LinksApi _api = new();
    private readonly HttpClient _client;

    public MeetDisplaysCardTests()
    {
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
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
    public void ShowsOneRowWithoutAPlatformLabel_ToAMeetOperator_WithOnePlatform()
    {
        // Arrange
        _context.AddAuthorization().SetAuthorized("operator").SetRoles("MeetOperator");
        _api.Links = [new MeetDisplayLink(1, "key-one")];

        // Act
        IRenderedComponent<MeetDisplaysCard> cut = Render(LiveMeetHandler.OngoingMeet());

        // Assert
        cut.WaitForAssertion(() => cut.Find(".displays-card-title").TextContent.ShouldBe("Skjáir"));
        cut.Find(".displays-card-note").TextContent.ShouldBe("Aðeins stjórnendur og mótsstjórar sjá þetta. Tenglarnir hætta að virka þegar mótinu lýkur.");
        cut.FindAll(".displays-card-row").ShouldHaveSingleItem();
        cut.FindAll(".displays-card-platform").ShouldBeEmpty();
        AngleSharp.Dom.IElement[] links = [.. cut.FindAll(".displays-card-btn")];
        links.Select(l => (l.TextContent, l.GetAttribute("href"))).ShouldBe([("Áhorfendur", "/displays/key-one/audience"), ("Upphitun", "/displays/key-one/warmup"), ("Hleðsla", "/displays/key-one/loaders"), ("Stigatafla", "/displays/key-one/scoreboard")]);
        links.Select(l => (l.GetAttribute("target"), l.GetAttribute("rel"))).ShouldBe([("_blank", "noopener noreferrer"), ("_blank", "noopener noreferrer"), ("_blank", "noopener noreferrer"), ("_blank", "noopener noreferrer")]);
        cut.FindAll($"a[href='/meets/{Slug}/platforms/1']").ShouldBeEmpty();
    }

    [Fact]
    public void LabelsEachRow_WithTwoPlatforms()
    {
        // Arrange
        _context.AddAuthorization().SetAuthorized("admin").SetRoles("Admin");
        _api.Links = [new MeetDisplayLink(1, "key-one"), new MeetDisplayLink(2, "key-two")];

        // Act
        IRenderedComponent<MeetDisplaysCard> cut = Render(LiveMeetHandler.OngoingMeet());

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".displays-card-platform").Select(p => p.TextContent).ShouldBe(["Pallur 1", "Pallur 2"]));
    }

    [Fact]
    public void IsHidden_ForAVisitor_WithoutAskingForTheLinks()
    {
        // Arrange
        _context.AddAuthorization();

        // Act
        IRenderedComponent<MeetDisplaysCard> cut = Render(LiveMeetHandler.OngoingMeet());

        // Assert
        cut.FindAll(".displays-card").ShouldBeEmpty();
        _api.Requests.ShouldBe(0);
    }

    [Fact]
    public void IsHidden_WhenTheMeetHasNoGroupsOrHasEnded()
    {
        // Arrange
        _context.AddAuthorization().SetAuthorized("operator").SetRoles("MeetOperator");
        _api.Links = [];

        // Act
        IRenderedComponent<MeetDisplaysCard> cut = Render(LiveMeetHandler.OngoingMeet());

        // Assert
        cut.WaitForAssertion(() => _api.Requests.ShouldBe(1));
        cut.FindAll(".displays-card").ShouldBeEmpty();
    }

    [Fact]
    public void IsHidden_OnAnInternationalMeet()
    {
        // Arrange
        _context.AddAuthorization().SetAuthorized("admin").SetRoles("Admin");
        _api.Links = [new MeetDisplayLink(1, "key-one")];

        // Act
        IRenderedComponent<MeetDisplaysCard> cut = Render(LiveMeetHandler.OngoingMeet() with { IsInternational = true });

        // Assert
        cut.FindAll(".displays-card").ShouldBeEmpty();
        _api.Requests.ShouldBe(0);
    }

    [Fact]
    public void RenewsOnePlatformsLinks_AfterConfirming()
    {
        // Arrange
        _context.AddAuthorization().SetAuthorized("operator").SetRoles("MeetOperator");
        _api.Links = [new MeetDisplayLink(1, "key-one"), new MeetDisplayLink(2, "key-two")];
        IRenderedComponent<MeetDisplaysCard> cut = Render(LiveMeetHandler.OngoingMeet());
        cut.WaitForAssertion(() => cut.FindAll(".displays-card-renew").Count.ShouldBe(2));
        cut.FindAll(".displays-card-renew")[1].Click();

        // Act
        cut.Find(".btn-confirm").Click();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".displays-card-btn").Select(l => l.GetAttribute("href")).ShouldContain("/displays/renewed-2/audience"));
        cut.FindAll(".displays-card-btn").Select(l => l.GetAttribute("href")).ShouldContain("/displays/renewed-2/scoreboard");
        _api.Renewed.ShouldBe([$"/meets/{Slug}/platforms/2/display-key/renewal"]);
        cut.FindAll(".displays-card-btn").Select(l => l.GetAttribute("href")).ShouldContain("/displays/key-one/audience");
    }

    private IRenderedComponent<MeetDisplaysCard> Render(MeetDetails meet) =>
        _context.Render<MeetDisplaysCard>(p => p.Add(c => c.Meet, meet));

    private sealed class LinksApi : HttpMessageHandler
    {
        private int _requests;

        internal List<MeetDisplayLink> Links { get; set; } = [];

        internal List<string> Renewed { get; } = [];

        internal int Requests => _requests;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string path = request.RequestUri!.AbsolutePath;

            if (request.Method == HttpMethod.Post)
            {
                Renewed.Add(path);
                int number = int.Parse(path.Split('/')[4], System.Globalization.CultureInfo.InvariantCulture);
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new MeetDisplayLink(number, $"renewed-{number}")) });
            }

            Interlocked.Increment(ref _requests);
            return Task.FromResult(path == $"/meets/{Slug}/displays"
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(Links) }
                : new HttpResponseMessage(HttpStatusCode.NotFound));
        }
    }
}
