using System.Net;
using System.Net.Http.Json;

using AngleSharp.Dom;

using Bunit;

using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Web.Client.Features.Meets.Components.Header;

using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Meets.Components.Header;

public sealed class MeetBarTests : IDisposable
{
    private const string Slug = "test-meet";

    private readonly BunitContext _context = new();
    private readonly ManagementApi _api = new();
    private readonly HttpClient _client;

    public MeetBarTests()
    {
        _client = new HttpClient(_api, disposeHandler: false) { BaseAddress = new Uri("https://api.example.com") };
        _context.Services.AddSingleton(_client);
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
    }

    public void Dispose()
    {
        _context.Dispose();
        _client.Dispose();
        _api.Dispose();
    }

    [Fact]
    public void ListsTheLinksInTheBarsOrder_WithTheirAddresses()
    {
        // Arrange
        _context.AddAuthorization().SetAuthorized("admin").SetRoles("Admin");
        _api.Management = new MeetManagement(true, true, true, [1, 2], true, true);

        // Act
        IRenderedComponent<MeetBar> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll("nav.meet-bar a").Count.ShouldBe(9));
        cut.Find("nav.meet-bar").GetAttribute("aria-label").ShouldBe("Mótið");
        cut.FindAll("nav.meet-bar a").Select(a => (a.TextContent, a.GetAttribute("href"))).ShouldBe(
        [
            ("Mótssíða", $"/meets/{Slug}"),
            ("Skráningar", $"/meets/{Slug}/registrations"),
            ("Holl og tímar", $"/meets/{Slug}/prepare"),
            ("Vigtun", $"/meets/{Slug}/weigh-in"),
            ("Statíf", $"/meets/{Slug}/racks"),
            ("Pallur 1", $"/meets/{Slug}/platforms/1"),
            ("Pallur 2", $"/meets/{Slug}/platforms/2"),
            ("Skrá úrslit", $"/meets/{Slug}/results"),
            ("Breyta", $"/meets/{Slug}/edit"),
        ]);
    }

    [Fact]
    public void ShowsOnlyTheLinksTheAnswerGives()
    {
        // Arrange
        _context.AddAuthorization().SetAuthorized("operator").SetRoles("MeetOperator");
        _api.Management = new MeetManagement(false, true, true, [], false, false);

        // Act
        IRenderedComponent<MeetBar> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll("nav.meet-bar a").Select(a => a.TextContent).ShouldBe(["Mótssíða", "Holl og tímar", "Vigtun", "Statíf"]));
    }

    [Fact]
    public void LeavesOutOnlyTheRacks_WhenTheMeetHasNoRackSettings()
    {
        // Arrange
        _context.AddAuthorization().SetAuthorized("operator").SetRoles("MeetOperator");
        _api.Management = new MeetManagement(false, true, false, [1], false, false);

        // Act
        IRenderedComponent<MeetBar> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll("nav.meet-bar a").Select(a => a.TextContent).ShouldBe(["Mótssíða", "Holl og tímar", "Vigtun", "Pallur 1"]));
    }

    [Fact]
    public void MarksTheCurrentPagesLinkOnly()
    {
        // Arrange
        _context.AddAuthorization().SetAuthorized("admin").SetRoles("Admin");
        _api.Management = new MeetManagement(true, false, false, [1], true, true);

        // Act
        IRenderedComponent<MeetBar> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll("nav.meet-bar a").Count.ShouldBe(5));
        IElement current = cut.FindAll("nav.meet-bar a[aria-current]").ShouldHaveSingleItem();
        current.TextContent.ShouldBe("Mótssíða");
        current.GetAttribute("aria-current").ShouldBe("page");
    }

    [Fact]
    public void MarksThePlatformWithTheCurrentNumber()
    {
        // Arrange
        _context.AddAuthorization().SetAuthorized("operator").SetRoles("MeetOperator");
        _api.Management = new MeetManagement(false, true, true, [1, 2], false, false);

        // Act
        IRenderedComponent<MeetBar> cut = _context.Render<MeetBar>(p => p
            .Add(c => c.Slug, Slug)
            .Add(c => c.Current, MeetBarPage.Platform)
            .Add(c => c.CurrentPlatform, 2));

        // Assert
        cut.WaitForAssertion(() => cut.FindAll("nav.meet-bar a[aria-current='page']").ShouldHaveSingleItem().TextContent.ShouldBe("Pallur 2"));
    }

    [Fact]
    public void IsLeftOut_WhenTheMeetPageWouldBeItsOnlyLink()
    {
        // Arrange
        _context.AddAuthorization().SetAuthorized("anna");
        _api.Management = new MeetManagement(false, false, false, [], false, false);

        // Act
        IRenderedComponent<MeetBar> cut = Render();

        // Assert
        cut.WaitForAssertion(() => _api.Requests.ShouldBe([$"/meets/{Slug}/management"]));
        cut.FindAll("nav").ShouldBeEmpty();
    }

    [Fact]
    public void IsLeftOut_WhileTheAnswerLoads()
    {
        // Arrange
        _context.AddAuthorization().SetAuthorized("admin").SetRoles("Admin");
        _api.Management = new MeetManagement(true, true, true, [], true, true);
        _api.Hold = true;

        // Act
        IRenderedComponent<MeetBar> cut = Render();

        // Assert
        cut.WaitForAssertion(() => _api.Requests.Count.ShouldBe(1));
        cut.FindAll("nav").ShouldBeEmpty();
    }

    [Fact]
    public void IsLeftOut_WhenTheRequestFails()
    {
        // Arrange
        _context.AddAuthorization().SetAuthorized("admin").SetRoles("Admin");
        _api.Status = HttpStatusCode.InternalServerError;

        // Act
        IRenderedComponent<MeetBar> cut = Render();

        // Assert
        cut.WaitForAssertion(() => _api.Requests.Count.ShouldBe(1));
        cut.FindAll("nav").ShouldBeEmpty();
    }

    [Fact]
    public void SendsNoRequest_ForAVisitor()
    {
        // Arrange
        _context.AddAuthorization();
        _api.Management = new MeetManagement(true, true, true, [1], true, true);

        // Act
        IRenderedComponent<MeetBar> cut = Render();

        // Assert
        cut.FindAll("nav").ShouldBeEmpty();
        _api.Requests.ShouldBeEmpty();
    }

    [Fact]
    public void ShowsTheMeetPageOnly_OnAWorkPage_WhileTheAnswerLoads()
    {
        // Arrange
        _context.AddAuthorization().SetAuthorized("admin").SetRoles("Admin");
        _api.Management = new MeetManagement(true, true, true, [], true, true);
        _api.Hold = true;

        // Act
        IRenderedComponent<MeetBar> cut = RenderOnWorkPage();

        // Assert
        cut.WaitForAssertion(() => _api.Requests.Count.ShouldBe(1));
        cut.FindAll("nav.meet-bar a").Select(a => (a.TextContent, a.GetAttribute("href"))).ShouldBe([("Mótssíða", $"/meets/{Slug}")]);
    }

    [Fact]
    public void ShowsTheMeetPageOnly_OnAWorkPage_WhenTheRequestFails()
    {
        // Arrange
        _context.AddAuthorization().SetAuthorized("admin").SetRoles("Admin");
        _api.Status = HttpStatusCode.InternalServerError;

        // Act
        IRenderedComponent<MeetBar> cut = RenderOnWorkPage();

        // Assert
        cut.WaitForAssertion(() => _api.Requests.Count.ShouldBe(1));
        cut.FindAll("nav.meet-bar a").Select(a => a.TextContent).ShouldBe(["Mótssíða"]);
    }

    [Fact]
    public void ShowsTheMeetPageOnly_OnAWorkPage_WhenTheViewerHasNoOtherLink()
    {
        // Arrange
        _context.AddAuthorization().SetAuthorized("anna");
        _api.Management = new MeetManagement(false, false, false, [], false, false);

        // Act
        IRenderedComponent<MeetBar> cut = RenderOnWorkPage();

        // Assert
        cut.WaitForAssertion(() => _api.Requests.Count.ShouldBe(1));
        cut.FindAll("nav.meet-bar a").Select(a => a.TextContent).ShouldBe(["Mótssíða"]);
        cut.FindAll("nav.meet-bar a[aria-current]").ShouldBeEmpty();
    }

    [Fact]
    public void MarksNoLink_OnAWorkPageWhoseLinkTheAnswerLeavesOut()
    {
        // Arrange
        _context.AddAuthorization().SetAuthorized("admin").SetRoles("Admin");
        _api.Management = new MeetManagement(true, false, false, [], true, true);

        // Act
        IRenderedComponent<MeetBar> cut = RenderOnWorkPage();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll("nav.meet-bar a").Count.ShouldBe(4));
        cut.FindAll("nav.meet-bar a[aria-current]").ShouldBeEmpty();
    }

    [Fact]
    public void ReadsTheAnswerAgain_WhenTheVersionChanges()
    {
        // Arrange
        _context.AddAuthorization().SetAuthorized("operator").SetRoles("MeetOperator");
        _api.Management = new MeetManagement(false, true, true, [1], false, false);
        IRenderedComponent<MeetBar> cut = RenderOnWorkPage();
        cut.WaitForAssertion(() => cut.FindAll("nav.meet-bar a").Count.ShouldBe(5));
        _api.Management = new MeetManagement(false, true, true, [1, 2], false, false);

        // Act
        cut.Render(p => p.Add(c => c.Version, 1));

        // Assert
        cut.WaitForAssertion(() => cut.FindAll("nav.meet-bar a").Select(a => a.TextContent).ShouldBe(["Mótssíða", "Holl og tímar", "Vigtun", "Statíf", "Pallur 1", "Pallur 2"]));
        _api.Requests.Count.ShouldBe(2);
    }

    [Fact]
    public void ScrollsTheCurrentLinkIntoView_OnceTheLinksAreShown()
    {
        // Arrange
        _context.AddAuthorization().SetAuthorized("admin").SetRoles("Admin");
        _api.Management = new MeetManagement(true, true, true, [1], true, true);

        BunitJSModuleInterop module = _context.JSInterop.SetupModule("./Features/Meets/Components/Header/MeetBar.razor.js");

        // Act
        IRenderedComponent<MeetBar> cut = RenderOnWorkPage();

        // Assert
        cut.WaitForAssertion(() => module.VerifyInvoke("scrollToCurrent"));
    }

    private IRenderedComponent<MeetBar> RenderOnWorkPage() =>
        _context.Render<MeetBar>(p => p
            .Add(c => c.Slug, Slug)
            .Add(c => c.Current, MeetBarPage.Preparation)
            .Add(c => c.AlwaysShowMeetLink, true));

    private IRenderedComponent<MeetBar> Render() =>
        _context.Render<MeetBar>(p => p.Add(c => c.Slug, Slug).Add(c => c.Current, MeetBarPage.Meet));

    private sealed class ManagementApi : HttpMessageHandler
    {
        internal MeetManagement Management { get; set; } = new(false, false, false, [], false, false);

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
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(Management) }
                : new HttpResponseMessage(Status);
        }
    }
}
