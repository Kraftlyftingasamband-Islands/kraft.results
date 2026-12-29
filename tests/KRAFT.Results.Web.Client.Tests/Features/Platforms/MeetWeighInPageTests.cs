using System.Net;
using System.Net.Http.Json;
using System.Reflection;

using Bunit;

using KRAFT.Results.Contracts;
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
        _context.AddAuthorization().SetAuthorized("operator").SetRoles("MeetOperator");
        _context.Services.AddSingleton(_httpClient);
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
    public void ShowsTheMeetsTitle_AndALinkBackToTheMeetPage()
    {
        // Act
        IRenderedComponent<MeetWeighInPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find("h1").TextContent.ShouldBe("Íslandsmót"));
        AngleSharp.Dom.IElement back = cut.Find("a.back-link");
        back.TextContent.ShouldBe("Til baka á mótssíðu");
        back.GetAttribute("href").ShouldBe("/meets/test-meet");
    }

    [Fact]
    public void LinksToBothPartsOfThePreparation_WithVigtunAsTheCurrentPage()
    {
        // Act
        IRenderedComponent<MeetWeighInPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll("nav[aria-label='Hluti undirbúnings'] a").Count.ShouldBe(2));
        IReadOnlyList<AngleSharp.Dom.IElement> links = cut.FindAll("nav[aria-label='Hluti undirbúnings'] a");
        links.Select(a => (a.TextContent, a.GetAttribute("href"))).ShouldBe([("Holl og tímar", "/meets/test-meet/prepare"), ("Vigtun", "/meets/test-meet/weigh-in")]);
        links[0].HasAttribute("aria-current").ShouldBeFalse();
        links[1].GetAttribute("aria-current").ShouldBe("page");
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

        // Act
        IRenderedComponent<MeetWeighInPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find("[role=alert]").TextContent.ShouldBe(message));
        cut.FindAll("h1").ShouldBeEmpty();
        cut.FindAll("nav").ShouldBeEmpty();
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

        internal List<string> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string path = request.RequestUri!.AbsolutePath;
            Requests.Add(path);

            if (request.Method == HttpMethod.Get && path == "/meets/test-meet/preparation/weigh-in")
            {
                MeetWeighIn weighIn = new(
                    "Íslandsmót",
                    Powerlifting,
                    [
                        new WeighInGroup(11, 1, [new WeighInLifter("edda", "Edda", 3, "Konur 63 kg", "63", null, null, [], RackSettings.None)]),
                        new WeighInGroup(12, 2, []),
                    ],
                    []);

                return Task.FromResult(LoadError is (HttpStatusCode status, string code)
                    ? new HttpResponseMessage(status) { Content = JsonContent.Create(new ErrorResponse(code, code)) }
                    : new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(weighIn) });
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        }
    }
}
