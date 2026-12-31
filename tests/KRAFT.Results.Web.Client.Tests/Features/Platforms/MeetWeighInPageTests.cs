using System.Net;
using System.Net.Http.Json;
using System.Reflection;

using Bunit;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.Web.Client.Features.Platforms;

using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Platforms;

public sealed class MeetWeighInPageTests : IDisposable
{
    private static readonly Discipline[] Powerlifting = [Discipline.Squat, Discipline.Bench, Discipline.Deadlift];

    private readonly BunitContext _context = new();
    private readonly WeighInPageApi _api = new();
    private readonly HttpClient _httpClient;

    public MeetWeighInPageTests()
    {
        _httpClient = new HttpClient(_api) { BaseAddress = new Uri("https://api.example.com") };
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        _context.AddAuthorization().SetAuthorized("operator").SetRoles("MeetOperator");
        _context.Services.AddSingleton(_httpClient);
        _context.Services.AddSingleton<TimeProvider>(new ManualTimeProvider());
    }

    [Fact]
    public void AdmitsAdminsAndMeetOperators()
    {
        // Act
        AuthorizeAttribute? attribute = typeof(MeetWeighInPage).GetCustomAttribute<AuthorizeAttribute>();

        // Assert
        attribute.ShouldNotBeNull();
        attribute.Roles.ShouldBe("Admin,MeetOperator");
    }

    [Fact]
    public void ShowsTheMeetsTitle_UnderTheMeetBar_WithoutALinkBack()
    {
        // Act
        IRenderedComponent<MeetWeighInPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find("h1").TextContent.ShouldBe("Íslandsmót"));
        cut.Find("nav.meet-bar").NextElementSibling!.TagName.ShouldBe("H1");
        cut.FindAll("a").ShouldNotContain(a => a.TextContent == "Til baka á mótssíðu");
    }

    [Fact]
    public void ShowsTheMeetBar_WithVigtunAsTheCurrentPage_AndNoLinksOfItsOwn()
    {
        // Act
        IRenderedComponent<MeetWeighInPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll("nav.meet-bar a").Count.ShouldBe(4));
        IReadOnlyList<AngleSharp.Dom.IElement> links = cut.FindAll("nav.meet-bar a");
        links.Select(a => (a.TextContent, a.GetAttribute("href"))).ShouldBe(
            [("Mótssíða", "/meets/test-meet"), ("Holl og tímar", "/meets/test-meet/prepare"), ("Vigtun", "/meets/test-meet/weigh-in"), ("Statíf", "/meets/test-meet/racks")]);
        cut.FindAll("nav.meet-bar a[aria-current='page']").ShouldHaveSingleItem().TextContent.ShouldBe("Vigtun");
        cut.FindAll("nav").ShouldHaveSingleItem();
    }

    [Fact]
    public void ShowsTheWeighIn_OpenOnTheFirstGroup_AfterOneRequestForItAndNoneForThePreparation()
    {
        // Act
        IRenderedComponent<MeetWeighInPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".wi-header h2").TextContent.ShouldBe("Vigtun, holl 1"));
        _api.Requests.ShouldBe(["/meets/test-meet/preparation/weigh-in"]);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, "Meets.NotFound", "Mótið fannst ekki.")]
    [InlineData(HttpStatusCode.Forbidden, "Forbidden", "Þú hefur ekki aðgang að undirbúningi þessa móts.")]
    [InlineData(HttpStatusCode.Conflict, ErrorCodes.PreparationInternationalMeet, "Alþjóðleg mót eru ekki undirbúin hér.")]
    [InlineData(HttpStatusCode.Conflict, ErrorCodes.PreparationChanged, "Ekki tókst að sækja vigtunina.")]
    [InlineData(HttpStatusCode.InternalServerError, "Unexpected", "Ekki tókst að sækja vigtunina.")]
    public void ExplainsWhyTheWeighInCannotBeShown(HttpStatusCode status, string code, string message)
    {
        // Arrange
        _api.LoadError = (status, code);
        _api.Management = new MeetManagement(false, false, false, [], false, false);

        // Act
        IRenderedComponent<MeetWeighInPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find("[role=alert]").TextContent.ShouldBe(message));
        cut.FindAll("h1").ShouldBeEmpty();
        cut.WaitForAssertion(() => _api.ManagementRead.ShouldBeTrue());
        cut.FindAll("nav.meet-bar a").Select(a => a.TextContent).ShouldBe(["Mótssíða"]);
    }

    public void Dispose()
    {
        _context.Dispose();
        _httpClient.Dispose();
        _api.Dispose();
    }

    private IRenderedComponent<MeetWeighInPage> Render() =>
        _context.Render<MeetWeighInPage>(parameters => parameters.Add(p => p.Slug, "test-meet"));

    private sealed class WeighInPageApi : HttpMessageHandler
    {
        internal (HttpStatusCode Status, string Code)? LoadError { get; set; }

        internal MeetManagement Management { get; set; } = new(false, true, true, [], false, false);

        internal bool ManagementRead { get; private set; }

        // The page's own reads; the meet bar's is kept apart in ManagementRead.
        internal List<string> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string path = request.RequestUri!.AbsolutePath;

            if (path == "/meets/test-meet/management")
            {
                ManagementRead = true;
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(Management) });
            }

            Requests.Add(path);

            if (request.Method == HttpMethod.Get && path == "/meets/test-meet/preparation/weigh-in")
            {
                MeetWeighIn weighIn = new(
                    "Íslandsmót",
                    Powerlifting,
                    [
                        new WeighInGroup(11, 1, 1, [new WeighInLifter("edda", "Edda", 3, "Konur 63 kg", "63", null, null, [], [], null)]),
                        new WeighInGroup(12, 2, 1, []),
                    ],
                    [],
                    []);

                return Task.FromResult(LoadError is (HttpStatusCode status, string code)
                    ? new HttpResponseMessage(status) { Content = JsonContent.Create(new ErrorResponse(code, code)) }
                    : new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(weighIn) });
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        }
    }
}
