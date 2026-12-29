using System.Net;
using System.Net.Http.Json;

using Bunit;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.Web.Client.Features.Meets.Components.Entry;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Meets.Components.Entry;

public sealed class AwaitingWeighInTests : IDisposable
{
    private readonly BunitContext _context = new();
    private readonly FakeHttpHandler _httpHandler = new();
    private readonly HttpClient _httpClient;
    private readonly List<int> _weighedIn = [];

    public AwaitingWeighInTests()
    {
        _httpClient = new HttpClient(_httpHandler) { BaseAddress = new Uri("http://localhost") };
        _context.Services.AddSingleton(_httpClient);
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
    }

    [Fact]
    public void RendersNothing_WhenNobodyWaits()
    {
        // Act
        IRenderedComponent<AwaitingWeighIn> cut = Render([]);

        // Assert
        cut.Markup.Trim().ShouldBeEmpty();
    }

    [Fact]
    public void ListsWaitingLiftersWithClassAgeCategoryAndClub()
    {
        // Act
        IRenderedComponent<AwaitingWeighIn> cut = Render([Gudrun(), Oskar()]);

        // Assert
        cut.Find("h2").TextContent.ShouldBe("Bíða vigtunar");
        cut.Find(".claim-pill--count").TextContent.ShouldBe("2");
        cut.FindAll(".claim-row-title").Select(t => t.TextContent).ShouldBe(["Guðrún Helgadóttir", "Óskar Ólafsson"]);
        cut.FindAll(".claim-row-meta").Select(m => m.TextContent).ShouldBe(["69 kg · Unglingaflokkur · Stjarnan", "74 kg · Unglingaflokkur · Massi"]);
        cut.Find("input").GetAttribute("aria-label").ShouldBe("Líkamsþyngd Guðrún Helgadóttir");
    }

    [Fact]
    public void LinksToRegistrationPage()
    {
        // Act
        IRenderedComponent<AwaitingWeighIn> cut = Render([Oskar()]);

        // Assert
        cut.Find(".awaiting-note").TextContent.ShouldStartWith("Keppendur sem mæta ekki eða ná ekki vigt verða hér áfram og fá engin úrslit.");
        AngleSharp.Dom.IElement link = cut.Find(".awaiting-note a");
        link.TextContent.ShouldBe("Breyta skráningu");
        link.GetAttribute("href").ShouldBe("/meets/test-meet/registrations");
    }

    [Fact]
    public async Task SendsRegisteredAgeCategory_AndReportsParticipation_WhenWeighedIn()
    {
        // Arrange
        _httpHandler.Response = () => new HttpResponseMessage(HttpStatusCode.Created) { Content = JsonContent.Create(new AddParticipantResponse(42)) };
        IRenderedComponent<AwaitingWeighIn> cut = Render([Oskar()]);

        // Act
        await cut.Find("input").InputAsync(new ChangeEventArgs { Value = "73.5" });
        await cut.Find("form").SubmitAsync();

        // Assert
        AddParticipantCommand sent = _httpHandler.Sent.ShouldHaveSingleItem();
        sent.ShouldBe(new AddParticipantCommand("oskar", 73.5m, "junior"));
        _httpHandler.Path.ShouldBe("/meets/7/participants");
        _weighedIn.ShouldBe([42]);
    }

    [Fact]
    public async Task ShowsClassMessageAndKeepsValue_WhenBodyWeightIsOutsideRegisteredClass()
    {
        // Arrange
        _httpHandler.Response = () => new HttpResponseMessage(HttpStatusCode.Conflict)
        {
            Content = JsonContent.Create(new ErrorResponse(ErrorCodes.MeetsOutsideRegisteredWeightClass, "The body weight is outside the weight class the lifter is registered in.")),
        };
        IRenderedComponent<AwaitingWeighIn> cut = Render([Oskar()]);

        // Act
        await cut.Find("input").InputAsync(new ChangeEventArgs { Value = "82,45" });
        await cut.Find("form").SubmitAsync();

        // Assert
        cut.Find("[role=alert]").TextContent.ShouldBe("82,45 kg er utan 74 kg flokks");
        cut.Find("input").GetAttribute("value").ShouldBe("82,45");
        cut.Find("input").ClassList.ShouldContain("awaiting-input--bad");
        cut.FindAll("form").Count.ShouldBe(1);
        _weighedIn.ShouldBeEmpty();
    }

    [Fact]
    public async Task ShowsAlreadyAdded_WhenAnotherAdminWeighedInFirst()
    {
        // Arrange
        _httpHandler.Response = () => new HttpResponseMessage(HttpStatusCode.Conflict)
        {
            Content = JsonContent.Create(new ErrorResponse("Meets.AthleteAlreadyRegistered", "Athlete is already registered in this meet.")),
        };
        IRenderedComponent<AwaitingWeighIn> cut = Render([Oskar()]);

        // Act
        await cut.Find("input").InputAsync(new ChangeEventArgs { Value = "73" });
        await cut.Find("form").SubmitAsync();

        // Assert
        cut.Find("[role=alert]").TextContent.ShouldBe("Keppandi er þegar skráður í þetta mót");
    }

    [Theory]
    [InlineData("gudrun", "weigh-in-oskar")]
    [InlineData("oskar", "weigh-in-gudrun")]
    public async Task FocusesBodyWeightOfTheLifterNextInTheList_WhenWeighedIn(string weighed, string expectedFocus)
    {
        // Arrange
        _httpHandler.Response = () => new HttpResponseMessage(HttpStatusCode.Created) { Content = JsonContent.Create(new AddParticipantResponse(42)) };
        IRenderedComponent<AwaitingWeighIn> cut = RenderReloading([Gudrun(), Oskar()]);

        // Act
        await cut.Find($"#weigh-in-{weighed}").InputAsync(new ChangeEventArgs { Value = "70" });
        await cut.Find($"#weigh-in-{weighed}").Closest("form")!.SubmitAsync();

        // Assert
        await cut.WaitForAssertionAsync(() => _context.JSInterop.Invocations
            .Where(i => i.Identifier == "Kraftresults.focusField")
            .Select(i => i.Arguments[0])
            .ShouldBe([expectedFocus]));
        cut.FindAll("form").Count.ShouldBe(1);
    }

    [Fact]
    public async Task ReturnsToTheSearch_WhenTheLastWaitingLifterIsWeighedIn()
    {
        // Arrange
        _httpHandler.Response = () => new HttpResponseMessage(HttpStatusCode.Created) { Content = JsonContent.Create(new AddParticipantResponse(42)) };
        IRenderedComponent<AwaitingWeighIn> cut = RenderReloading([Oskar()]);

        // Act
        await cut.Find("input").InputAsync(new ChangeEventArgs { Value = "73" });
        await cut.Find("form").SubmitAsync();

        // Assert
        await cut.WaitForAssertionAsync(() => _context.JSInterop.VerifyInvoke("Kraftresults.focusSearch"));
        _context.JSInterop.Invocations.ShouldNotContain(i => i.Identifier == "Kraftresults.focusField");
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("0")]
    public async Task RefusesUnreadableBodyWeight_WithoutSending(string typed)
    {
        // Arrange
        IRenderedComponent<AwaitingWeighIn> cut = Render([Oskar()]);

        // Act
        await cut.Find("input").InputAsync(new ChangeEventArgs { Value = typed });
        await cut.Find("form").SubmitAsync();

        // Assert
        cut.Find("[role=alert]").TextContent.ShouldBe("Ekki gild þyngd");
        _httpHandler.Sent.ShouldBeEmpty();
    }

    public void Dispose()
    {
        _httpClient.Dispose();
        _httpHandler.Dispose();
        _context.Dispose();
    }

    private static AwaitingWeighInLifter Gudrun() =>
        new("gudrun", "Guðrún Helgadóttir", "junior", "Unglingaflokkur", 3, "69", "Stjarnan");

    private static AwaitingWeighInLifter Oskar() =>
        new("oskar", "Óskar Ólafsson", "junior", "Unglingaflokkur", 4, "74", "Massi");

    private IRenderedComponent<AwaitingWeighIn> Render(IReadOnlyList<AwaitingWeighInLifter> lifters) =>
        _context.Render<AwaitingWeighIn>(p => p
            .Add(c => c.MeetId, 7)
            .Add(c => c.MeetSlug, "test-meet")
            .Add(c => c.Lifters, lifters)
            .Add(c => c.OnWeighedIn, (int id) => _weighedIn.Add(id)));

    // Reads the list again after each weigh-in, as the page does, so the weighed lifter leaves it.
    private IRenderedComponent<AwaitingWeighIn> RenderReloading(IReadOnlyList<AwaitingWeighInLifter> lifters)
    {
        IRenderedComponent<AwaitingWeighIn>? cut = null;
        List<AwaitingWeighInLifter> waiting = [.. lifters];
        string? submitted = null;

        cut = _context.Render<AwaitingWeighIn>(p => p
            .Add(c => c.MeetId, 7)
            .Add(c => c.MeetSlug, "test-meet")
            .Add(c => c.Lifters, waiting)
            .Add(c => c.OnWeighedIn, (int _) =>
            {
                waiting.RemoveAll(l => l.AthleteSlug == submitted);
                cut!.Render(p => p.Add(c => c.Lifters, [.. waiting]));
            }));

        _httpHandler.OnSent = command => submitted = command.AthleteSlug;
        return cut;
    }

    private sealed class FakeHttpHandler : HttpMessageHandler
    {
        public Func<HttpResponseMessage> Response { get; set; } = () => new HttpResponseMessage(HttpStatusCode.InternalServerError);

        public List<AddParticipantCommand> Sent { get; } = [];

        public string? Path { get; private set; }

        public Action<AddParticipantCommand>? OnSent { get; set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Path = request.RequestUri?.AbsolutePath;
            AddParticipantCommand command = (await request.Content!.ReadFromJsonAsync<AddParticipantCommand>(cancellationToken))!;
            Sent.Add(command);
            OnSent?.Invoke(command);
            return Response();
        }
    }
}
