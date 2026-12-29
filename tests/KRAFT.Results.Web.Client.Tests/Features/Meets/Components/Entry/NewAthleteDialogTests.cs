using System.Net;
using System.Net.Http.Json;

using Bunit;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Contracts.Clubs;
using KRAFT.Results.Contracts.Countries;
using KRAFT.Results.Web.Client.Features.Meets.Components.Entry;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Meets.Components.Entry;

public sealed class NewAthleteDialogTests : IDisposable
{
    private readonly BunitContext _context = new();
    private readonly FakeHttpHandler _httpHandler = new();
    private readonly HttpClient _httpClient;
    private readonly List<AthleteSummary> _created = [];
    private int _cancelCount;

    public NewAthleteDialogTests()
    {
        _httpClient = new HttpClient(_httpHandler) { BaseAddress = new Uri("http://localhost") };
        _context.Services.AddSingleton(_httpClient);
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
    }

    [Fact]
    public async Task ShowsTitleMeetAndFields_WhenOpened()
    {
        // Arrange
        IRenderedComponent<NewAthleteDialog> cut = await OpenAsync("Guðrún");

        // Assert
        cut.Find("h2").TextContent.ShouldBe("Nýr keppandi");
        cut.Find(".edit-dialog-context").TextContent.ShouldBe("Test Meet, 15.03.2024");
        cut.FindAll(".form-label").Select(l => l.TextContent.Trim())
            .ShouldBe(["Fornafn", "Eftirnafn", "Fæðingardagur", "Kyn", "Land", "Félag", "Í félaginu frá"]);
        cut.FindAll("button").Select(b => b.TextContent.Trim()).ShouldBe(["Hætta við", "Stofna og velja"]);
    }

    [Fact]
    public async Task FillsLastWordAsLastNameAndEarlierWordsAsFirstName_WhenSearchHasSeveralWords()
    {
        // Arrange
        IRenderedComponent<NewAthleteDialog> cut = await OpenAsync("  Anna   María Jónsdóttir ");

        // Assert
        cut.Find("#na-first-name").GetAttribute("value").ShouldBe("Anna María");
        cut.Find("#na-last-name").GetAttribute("value").ShouldBe("Jónsdóttir");
    }

    [Fact]
    public async Task FillsFirstNameOnly_WhenSearchIsOneWord()
    {
        // Arrange
        IRenderedComponent<NewAthleteDialog> cut = await OpenAsync("Guðrún");

        // Assert
        cut.Find("#na-first-name").GetAttribute("value").ShouldBe("Guðrún");
        cut.Find("#na-last-name").GetAttribute("value").ShouldBeNullOrEmpty();
    }

    [Fact]
    public async Task PresetsJoiningDateToFirstOfMeetYearAndCountryToIceland()
    {
        // Arrange
        IRenderedComponent<NewAthleteDialog> cut = await OpenAsync("Guðrún");

        // Assert
        cut.Find("#na-club-start-date").GetAttribute("value").ShouldBe("2024-01-01");
        cut.Find("#na-country").GetAttribute("value").ShouldBe("ISL");
    }

    [Fact]
    public async Task ListsClubsAfterPrompt()
    {
        // Arrange
        IRenderedComponent<NewAthleteDialog> cut = await OpenAsync("Guðrún");

        // Assert
        cut.FindAll("#na-club option").Select(o => o.TextContent).ShouldBe(["-- Veldu félag --", "Ármann", "Stjarnan"]);
        cut.Find("#na-club option").GetAttribute("value").ShouldBe("0");
    }

    [Fact]
    public async Task ShowsClubRequiredAndPostsNothing_WhenNoClubIsChosen()
    {
        // Arrange
        IRenderedComponent<NewAthleteDialog> cut = await OpenAsync("Guðrún Helgadóttir");
        FillRequiredFields(cut, club: null);

        // Act
        await cut.Find("form").SubmitAsync();

        // Assert
        cut.Find("#na-club-error .validation-message").TextContent.ShouldBe("Vinsamlegast veldu félag");
        _httpHandler.PostedBodies.ShouldBeEmpty();
    }

    [Fact]
    public async Task PostsTheAthleteWithClubAndJoiningDate_WhenCreated()
    {
        // Arrange
        IRenderedComponent<NewAthleteDialog> cut = await OpenAsync("Guðrún Helgadóttir");
        FillRequiredFields(cut, club: "2");

        // Act
        await cut.Find("form").SubmitAsync();

        // Assert
        CreateAthleteCommand posted = System.Text.Json.JsonSerializer.Deserialize<CreateAthleteCommand>(
            _httpHandler.PostedBodies.ShouldHaveSingleItem(), System.Text.Json.JsonSerializerOptions.Web)!;
        posted.ShouldBe(new CreateAthleteCommand("Guðrún", "Helgadóttir", "ISL", 2, new DateOnly(2001, 9, 4), "f", new DateOnly(2024, 1, 1)));
    }

    [Fact]
    public async Task ReportsTheCreatedAthleteForTheMeetAndCloses_WhenCreated()
    {
        // Arrange
        IRenderedComponent<NewAthleteDialog> cut = await OpenAsync("Guðrún Helgadóttir");
        FillRequiredFields(cut, club: "2");

        // Act
        await cut.Find("form").SubmitAsync();

        // Assert
        _created.ShouldHaveSingleItem().Slug.ShouldBe("gudrun-helgadottir-2");
        _httpHandler.Requests.ShouldContain("/athletes?search=Gu%C3%B0r%C3%BAn%20Helgad%C3%B3ttir&meetDate=2024-03-15&meet=test-meet");
        Closed().ShouldBeTrue();
    }

    [Fact]
    public async Task ShowsDuplicateMessageAndStaysOpen_WhenAthleteWithSameNameAndBirthDateExists()
    {
        // Arrange
        _httpHandler.CreateResponse = () => new HttpResponseMessage(HttpStatusCode.Conflict)
        {
            Content = JsonContent.Create(new ErrorResponse(ErrorCodes.AthletesAlreadyExists, "Athlete already exists.")),
        };
        IRenderedComponent<NewAthleteDialog> cut = await OpenAsync("Guðrún Helgadóttir");
        FillRequiredFields(cut, club: "2");

        // Act
        await cut.Find("form").SubmitAsync();

        // Assert
        cut.Find("[role='alert']").TextContent.ShouldBe("Keppandi með þessu nafni og fæðingardegi er þegar til.");
        _created.ShouldBeEmpty();
        Closed().ShouldBeFalse();
    }

    [Fact]
    public async Task ShowsGenericErrorAndStaysOpen_WhenCreateFails()
    {
        // Arrange
        _httpHandler.CreateResponse = () => new HttpResponseMessage(HttpStatusCode.InternalServerError);
        IRenderedComponent<NewAthleteDialog> cut = await OpenAsync("Guðrún Helgadóttir");
        FillRequiredFields(cut, club: "2");

        // Act
        await cut.Find("form").SubmitAsync();

        // Assert
        cut.Find("[role='alert']").TextContent.ShouldBe("Villa kom upp. Reyndu aftur síðar.");
        _created.ShouldBeEmpty();
        Closed().ShouldBeFalse();
    }

    [Fact]
    public async Task ClosesWithoutRequest_WhenCancelled()
    {
        // Arrange
        IRenderedComponent<NewAthleteDialog> cut = await OpenAsync("Guðrún Helgadóttir");
        FillRequiredFields(cut, club: "2");

        // Act
        await cut.Find(".edit-dialog-cancel").ClickAsync(new());

        // Assert
        _httpHandler.PostedBodies.ShouldBeEmpty();
        _cancelCount.ShouldBe(1);
        Closed().ShouldBeTrue();
    }

    [Fact]
    public async Task StartsFromTheNewSearch_WhenOpenedAgain()
    {
        // Arrange
        IRenderedComponent<NewAthleteDialog> cut = await OpenAsync("Guðrún Helgadóttir");
        FillRequiredFields(cut, club: "2");

        // Act
        await cut.InvokeAsync(() => cut.Instance.ShowAsync("Páll"));

        // Assert
        cut.Find("#na-first-name").GetAttribute("value").ShouldBe("Páll");
        cut.Find("#na-last-name").GetAttribute("value").ShouldBeNullOrEmpty();
        cut.Find("#na-club").GetAttribute("value").ShouldBe("0");
    }

    public void Dispose()
    {
        _context.Dispose();
        _httpClient.Dispose();
        _httpHandler.Dispose();
    }

    private static void FillRequiredFields(IRenderedComponent<NewAthleteDialog> cut, string? club)
    {
        cut.Find("#na-date-of-birth").Change("2001-09-04");
        cut.Find("#na-gender").Change("f");

        if (club is not null)
        {
            cut.Find("#na-club").Change(club);
        }
    }

    private bool Closed() =>
        _context.JSInterop.Invocations.Any(i => i.Identifier == "Kraftresults.closeDialog" && (string?)i.Arguments[0] == "na");

    private async Task<IRenderedComponent<NewAthleteDialog>> OpenAsync(string searchText)
    {
        IRenderedComponent<NewAthleteDialog> cut = _context.Render<NewAthleteDialog>(p => p
            .Add(c => c.Id, "na")
            .Add(c => c.MeetTitle, "Test Meet")
            .Add(c => c.MeetStartDate, new DateOnly(2024, 3, 15))
            .Add(c => c.MeetSlug, "test-meet")
            .Add(c => c.OnCreated, EventCallback.Factory.Create<AthleteSummary>(this, a => _created.Add(a)))
            .Add(c => c.OnCancel, EventCallback.Factory.Create(this, () => _cancelCount++)));

        await cut.InvokeAsync(() => cut.Instance.ShowAsync(searchText));
        return cut;
    }

    private sealed class FakeHttpHandler : HttpMessageHandler
    {
        public List<string> Requests { get; } = [];

        public List<string> PostedBodies { get; } = [];

        public Func<HttpResponseMessage> CreateResponse { get; set; } = () => new HttpResponseMessage(HttpStatusCode.Created)
        {
            Content = JsonContent.Create(new CreateAthleteResponse(42, "gudrun-helgadottir-2")),
        };

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string path = request.RequestUri!.AbsolutePath;
            Requests.Add(request.RequestUri.PathAndQuery);

            if (request.Method == HttpMethod.Post && path == "/athletes")
            {
                PostedBodies.Add(await request.Content!.ReadAsStringAsync(cancellationToken));
                return CreateResponse();
            }

            return path switch
            {
                "/countries" => Json(new CountrySummary[] { new("DEN", "Danmörk"), new("ISL", "Ísland") }),
                "/teams/options" => Json(new ClubOption[] { new(1, "Ármann"), new(2, "Stjarnan") }),
                "/athletes" => Json(new AthleteSummary[]
                {
                    new("gudrun-helgadottir", "Guðrún Helgadóttir", 1980, "f", ["open", "masters1"], 12, "Ármann", false),
                    new("gudrun-helgadottir-2", "Guðrún Helgadóttir", 2001, "f", ["junior", "open"], 0, "Stjarnan", false),
                }),
                _ => new HttpResponseMessage(HttpStatusCode.NotFound),
            };
        }

        private static HttpResponseMessage Json<T>(T value) => new(HttpStatusCode.OK) { Content = JsonContent.Create(value) };
    }
}
