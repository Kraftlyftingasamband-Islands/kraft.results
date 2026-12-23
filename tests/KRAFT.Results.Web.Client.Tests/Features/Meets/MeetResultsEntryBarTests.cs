using System.Net;
using System.Net.Http.Json;

using AngleSharp.Dom;

using Bunit;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Contracts.Countries;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Web.Client.Features.Meets;
using KRAFT.Results.Web.Client.Features.Meets.Components.Entry;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Meets;

public sealed class MeetResultsEntryBarTests : IDisposable
{
    private readonly BunitContext _context = new();
    private readonly List<MeetParticipation> _participations = [];
    private readonly BarApi _api = new();

    [Fact]
    public void FillsClubAgeCategoryAndFocusesBodyWeight_WhenAthleteWithKnownClubIsChosen()
    {
        // Arrange
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();

        // Act
        ChooseAthlete(cut, "Jón");

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("#team-input option").TextContent.ShouldBe("Ármann");
            cut.Find("#age-category-select").InnerHtml.ShouldContain("value=\"junior\"");
            cut.Find("#bodyweight-input").HasAttribute("disabled").ShouldBeFalse();
        });
        cut.WaitForAssertion(() => FocusedIds().Count.ShouldBe(1));
    }

    [Fact]
    public void ShowsClubDisabled_WhenAthleteIsChosen()
    {
        // Arrange
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();

        // Act
        ChooseAthlete(cut, "Jón");

        // Assert
        cut.WaitForAssertion(() => cut.Find("#bodyweight-input").HasAttribute("disabled").ShouldBeFalse());
        cut.Find("#team-input").HasAttribute("disabled").ShouldBeTrue();
        cut.FindAll("#team-input option").ShouldHaveSingleItem();
    }

    [Fact]
    public void ShowsClubOnMeetDate_WhenItIsNotAClubOption()
    {
        // Arrange
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();

        // Act
        ChooseAthlete(cut, "Gunnar");

        // Assert
        cut.WaitForAssertion(() => cut.Find("#bodyweight-input").HasAttribute("disabled").ShouldBeFalse());
        cut.Find("#team-input option").TextContent.ShouldBe("Óþekkt félag");
    }

    [Fact]
    public void ShowsForeignClub_WhenAthletesClubOnMeetDateIsAForeignClub()
    {
        // Arrange
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();

        // Act
        ChooseAthlete(cut, "Sven");

        // Assert
        cut.WaitForAssertion(() => cut.Find("#bodyweight-input").HasAttribute("disabled").ShouldBeFalse());
        cut.Find("#team-input option").TextContent.ShouldBe("Svíþjóð");
    }

    [Fact]
    public void ShowsNoClub_WhenAthleteHasNoClubOnMeetDate()
    {
        // Arrange
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();

        // Act
        ChooseAthlete(cut, "Pétur");

        // Assert
        cut.WaitForAssertion(() => cut.Find("#bodyweight-input").HasAttribute("disabled").ShouldBeFalse());
        cut.Find("#team-input option").TextContent.ShouldBe("Ekkert félag");
    }

    [Fact]
    public void SearchesAthletesOnMeetDate()
    {
        // Arrange
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();

        // Act
        ChooseAthlete(cut, "Jón");

        // Assert
        _api.Requests.ShouldContain(r => r.StartsWith("/athletes?search=", StringComparison.Ordinal) && r.Contains("&meetDate=", StringComparison.Ordinal));
    }

    [Fact]
    public void PostsNoClub_WhenLifterIsAdded()
    {
        // Arrange
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();
        ChooseAthlete(cut, "Jón");
        cut.WaitForAssertion(() => cut.Find("#bodyweight-input").HasAttribute("disabled").ShouldBeFalse());
        cut.Find("#bodyweight-input").Input("82,5");

        // Act
        cut.Find("form").Submit();

        // Assert
        cut.WaitForAssertion(() => _api.PostedBodies.ShouldHaveSingleItem().ShouldNotContain("ClubId", Case.Insensitive));
    }

    [Fact]
    public void AsksForNoClubList()
    {
        // Arrange
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();

        // Act
        ChooseAthlete(cut, "Jón");

        // Assert
        cut.WaitForAssertion(() => cut.Find("#bodyweight-input").HasAttribute("disabled").ShouldBeFalse());
        _api.Requests.ShouldNotContain("/teams/options");
    }

    [Fact]
    public void ResetsClubToNoClub_WhenLifterIsAdded()
    {
        // Arrange
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();
        ChooseAthlete(cut, "Jón");
        cut.WaitForAssertion(() => cut.Find("#team-input option").TextContent.ShouldBe("Ármann"));
        cut.Find("#bodyweight-input").Input("82,5");

        // Act
        cut.Find("form").Submit();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".entry-row.is-new").Count.ShouldBe(1));
        cut.Find("#team-input option").TextContent.ShouldBe("Ekkert félag");
    }

    [Fact]
    public void DoesNotOfferAthleteAlreadyInTheMeet()
    {
        // Arrange
        _participations.Add(MakeParticipation(1, "Jón Jónsson", "jon-jonsson"));
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();

        // Act
        cut.WaitForAssertion(() => cut.Find("#athlete-input"));
        cut.Find("#athlete-input").Input("Jó");

        // Assert
        cut.WaitForAssertion(() => _api.Requests.ShouldContain(r => r.Contains("/athletes?search=", StringComparison.Ordinal)));
        cut.FindAll("#athlete-listbox li").ShouldBeEmpty();
    }

    [Fact]
    public void AddsLifterHighlightsRowAndFocusesAthleteSearch_WhenBodyWeightIsSubmitted()
    {
        // Arrange
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();
        cut.WaitForAssertion(() => cut.Find(".add-toggle"));
        cut.Find(".add-toggle").Click();
        string athleteInputId = FocusedIds().ShouldHaveSingleItem();
        ChooseAthlete(cut, "Jón");
        cut.WaitForAssertion(() => cut.Find("#bodyweight-input").HasAttribute("disabled").ShouldBeFalse());
        string bodyWeightInputId = FocusedIds()[^1];

        // Act
        cut.Find("#bodyweight-input").Input("82,5");
        cut.Find("form").Submit();

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.FindAll(".entry-row.is-new").Count.ShouldBe(1);
            cut.Find(".entry-class").TextContent.ShouldBe("83 kg");
            cut.Find("#athlete-input").GetAttribute("value").ShouldBeNullOrEmpty();
        });
        _api.PostedBodyWeights.ShouldBe([82.5m]);
        bodyWeightInputId.ShouldNotBe(athleteInputId);
        FocusedIds()[^1].ShouldBe(athleteInputId);
    }

    [Fact]
    public void AddsLifter_WhenAthleteIsChosenWithEnterAndBodyWeightIsSubmittedWithEnter()
    {
        // Arrange
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();
        cut.WaitForAssertion(() => cut.Find("#athlete-input"));
        cut.Find("#athlete-input").Input("Jón");
        cut.WaitForAssertion(() => cut.FindAll("#athlete-listbox li").Count.ShouldBe(1));
        cut.Find("#athlete-input").KeyDown(new KeyboardEventArgs { Key = "Enter" });
        cut.WaitForAssertion(() => cut.Find("#bodyweight-input").HasAttribute("disabled").ShouldBeFalse());

        // Act
        cut.Find("#bodyweight-input").Input("82,5");
        cut.Find("form").Submit();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".entry-row.is-new").Count.ShouldBe(1));
        _api.PostedBodyWeights.ShouldBe([82.5m]);
    }

    [Fact]
    public void ShowsAlreadyRegisteredMessage_WhenAddReturnsConflict()
    {
        // Arrange
        _api.PostStatus = HttpStatusCode.Conflict;
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();
        ChooseAthlete(cut, "Jón");
        cut.WaitForAssertion(() => cut.Find("#bodyweight-input").HasAttribute("disabled").ShouldBeFalse());

        // Act
        cut.Find("#bodyweight-input").Input("82,5");
        cut.Find("form").Submit();

        // Assert
        cut.WaitForAssertion(() => cut.Find("[role='alert']").TextContent.ShouldBe("Keppandi er þegar skráður í þetta mót"));
    }

    [Fact]
    public void ShowsNoWeightClassMessageAndKeepsValues_WhenNoClassMatchesBodyWeight()
    {
        // Arrange
        _api.PostStatus = HttpStatusCode.BadRequest;
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();
        ChooseAthlete(cut, "Jón");
        cut.WaitForAssertion(() => cut.Find("#bodyweight-input").HasAttribute("disabled").ShouldBeFalse());

        // Act
        cut.Find("#bodyweight-input").Input("12");
        cut.Find("form").Submit();

        // Assert
        cut.WaitForAssertion(() => cut.Find("[role='alert']").TextContent.ShouldBe("Enginn þyngdarflokkur passar við þessa líkamsþyngd."));
        cut.Find("#bodyweight-input").GetAttribute("value").ShouldBe("12");
        cut.FindAll(".entry-row").ShouldBeEmpty();
    }

    [Fact]
    public void ShowsSavedAttemptCountOfFullyEnteredLifters()
    {
        // Arrange
        _participations.Add(MakeParticipation(1, "Jón Jónsson", "jon-jonsson", complete: true));
        _participations.Add(MakeParticipation(2, "Gunnar Gunnarsson", "gunnar"));

        // Act
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find(".entry-count").TextContent.ShouldBe("1 af 2 fullskráðir");
            cut.Find(".entry-filter-chip").TextContent.ShouldBe("Með auða reiti (1)");
            cut.Find(".entry-filter-chip").GetAttribute("aria-pressed").ShouldBe("false");
        });
    }

    [Fact]
    public void ShowsOnlyLiftersWithEmptyFields_WhenFilterIsOn()
    {
        // Arrange
        _participations.Add(MakeParticipation(1, "Jón Jónsson", "jon-jonsson", complete: true));
        _participations.Add(MakeParticipation(2, "Gunnar Gunnarsson", "gunnar"));
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();
        cut.WaitForAssertion(() => cut.FindAll(".entry-athlete").Count.ShouldBe(2));

        // Act
        cut.Find(".entry-filter-chip").Click();

        // Assert
        cut.FindAll(".entry-athlete").Select(a => a.TextContent).ShouldBe(["Gunnar Gunnarsson"]);
        cut.Find(".entry-filter-chip").GetAttribute("aria-pressed").ShouldBe("true");
    }

    [Fact]
    public void ShowsNoBlankFieldsMessage_WhenFilterIsOnAndEveryoneIsComplete()
    {
        // Arrange
        _participations.Add(MakeParticipation(1, "Jón Jónsson", "jon-jonsson", complete: true));
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();
        cut.WaitForAssertion(() => cut.FindAll(".entry-athlete").Count.ShouldBe(1));

        // Act
        cut.Find(".entry-filter-chip").Click();

        // Assert
        cut.Find(".entry-empty").TextContent.ShouldBe("Engir auðir reitir eru eftir.");
    }

    [Fact]
    public void KeepsLifterCompletedWhileFilterIsOnAndShowsNewLifter_UntilFilterIsTurnedOff()
    {
        // Arrange
        _participations.Add(MakeParticipation(1, "Gunnar Gunnarsson", "gunnar"));
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();
        cut.WaitForAssertion(() => cut.FindAll(".entry-athlete").Count.ShouldBe(1));
        cut.Find(".entry-filter-chip").Click();
        _participations[0] = MakeParticipation(1, "Gunnar Gunnarsson", "gunnar", complete: true);

        // Act
        ChooseAthlete(cut, "Jón");
        cut.WaitForAssertion(() => cut.Find("#bodyweight-input").HasAttribute("disabled").ShouldBeFalse());
        cut.Find("#bodyweight-input").Input("82,5");
        cut.Find("form").Submit();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".entry-athlete").Select(a => a.TextContent).ShouldBe(["Gunnar Gunnarsson", "Jón Jónsson"]));
        cut.Find(".entry-count").TextContent.ShouldBe("1 af 2 fullskráðir");
        cut.Find(".entry-filter-chip").Click();
        cut.FindAll(".entry-athlete").Count.ShouldBe(2);
        cut.Find(".entry-filter-chip").GetAttribute("aria-pressed").ShouldBe("false");
    }

    [Fact]
    public async Task CountsLifterAsComplete_WhenTheLastEmptyFieldIsSavedOnThePage()
    {
        // Arrange
        _participations.Add(MakeParticipation(1, "Gunnar Gunnarsson", "gunnar", attempts: CompleteAttempts().SkipLast(1)));
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();
        await cut.WaitForAssertionAsync(() => cut.Find(".entry-count").TextContent.ShouldBe("0 af 1 fullskráðir"));

        // Act
        await CommitAsync(cut, 1, Discipline.Deadlift, 3, "110");

        // Assert
        await cut.WaitForAssertionAsync(() =>
        {
            cut.Find(".entry-count").TextContent.ShouldBe("1 af 1 fullskráðir");
            cut.Find(".entry-filter-chip").TextContent.ShouldBe("Með auða reiti (0)");
        });
        _api.AttemptWrites.ShouldBe([$"PUT /meets/1/participants/1/attempts/{(int)Discipline.Deadlift}/3"]);
    }

    [Fact]
    public async Task LeavesLifterCompletedOnThePageOutOfTheFilter_WhenFilterIsTurnedOn()
    {
        // Arrange
        _participations.Add(MakeParticipation(1, "Gunnar Gunnarsson", "gunnar", attempts: CompleteAttempts().SkipLast(1)));
        _participations.Add(MakeParticipation(2, "Jón Jónsson", "jon-jonsson"));
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();
        await cut.WaitForAssertionAsync(() => cut.FindAll(".entry-athlete").Count.ShouldBe(2));
        await CommitAsync(cut, 1, Discipline.Deadlift, 3, "110");
        await cut.WaitForAssertionAsync(() => cut.Find(".entry-count").TextContent.ShouldBe("1 af 2 fullskráðir"));

        // Act
        await cut.Find(".entry-filter-chip").ClickAsync(new MouseEventArgs());

        // Assert
        cut.FindAll(".entry-athlete").Select(a => a.TextContent).ShouldBe(["Jón Jónsson"]);
    }

    [Fact]
    public async Task ShowsAttemptsSavedOnThePage_WhenFilterIsTurnedOnAndOff()
    {
        // Arrange
        _participations.Add(MakeParticipation(1, "Gunnar Gunnarsson", "gunnar", gender: "F"));
        _participations.Add(MakeParticipation(2, "Jón Jónsson", "jon-jonsson", complete: true));
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();
        await cut.WaitForAssertionAsync(() => cut.FindAll(".entry-athlete").Count.ShouldBe(2));
        await CommitAsync(cut, 1, Discipline.Squat, 1, "200");
        await cut.WaitForAssertionAsync(() => _api.AttemptWrites.Count.ShouldBe(1));

        // Act
        await cut.Find(".entry-filter-chip").ClickAsync(new MouseEventArgs());
        await cut.Find(".entry-filter-chip").ClickAsync(new MouseEventArgs());

        // Assert
        await cut.WaitForAssertionAsync(() => cut.Find($"#attempt-1-{(int)Discipline.Squat}-1").GetAttribute("value").ShouldBe("200,0"));
    }

    [Fact]
    public void OpensAddFieldsWithToggleButton()
    {
        // Arrange
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();
        cut.WaitForAssertion(() => cut.Find(".add-toggle"));
        cut.Find(".add-toggle").TextContent.ShouldBe("Bæta við keppanda");
        cut.Find(".add-toggle").GetAttribute("aria-expanded").ShouldBe("false");

        // Act
        cut.Find(".add-toggle").Click();

        // Assert
        cut.Find(".add-toggle").TextContent.ShouldBe("Loka");
        cut.Find(".add-toggle").GetAttribute("aria-expanded").ShouldBe("true");
        cut.Find(".add-participant-form").ClassList.ShouldContain("is-open");
        FocusedIds().ShouldHaveSingleItem().ShouldNotBeNullOrEmpty();
    }

    public void Dispose()
    {
        _api.Dispose();
        _context.Dispose();
    }

    private static MeetParticipation MakeParticipation(
        int id,
        string athlete,
        string slug,
        bool complete = false,
        IEnumerable<MeetAttempt>? attempts = null,
        string gender = "M") =>
        new(
            ParticipationId: id,
            MeetId: 1,
            Rank: id,
            Athlete: athlete,
            AthleteSlug: slug,
            Gender: gender,
            YearOfBirth: 1990,
            AgeCategory: "Open",
            AgeCategorySlug: "open",
            WeightCategory: "83",
            Club: string.Empty,
            ClubSlug: string.Empty,
            ClubLogoImageFilename: null,
            Country: new ParticipationCountry("ISL", "IS", "Ísland"),
            BodyWeight: 82.5m,
            Total: 0m,
            IpfPoints: 0m,
            Disqualified: false,
            Attempts: attempts?.ToList() ?? (complete ? CompleteAttempts() : []));

    private static List<MeetAttempt> CompleteAttempts()
    {
        Discipline[] disciplines = [Discipline.Squat, Discipline.Bench, Discipline.Deadlift];

        return
        [
            .. disciplines.SelectMany(d => Enumerable.Range(1, 3).Select(r => new MeetAttempt(d, (short)r, 100m + r, true))),
        ];
    }

    private static void ChooseAthlete(IRenderedComponent<MeetResultsEntryPage> cut, string search)
    {
        cut.WaitForAssertion(() => cut.Find("#athlete-input"));
        cut.Find("#athlete-input").Input(search);
        cut.WaitForAssertion(() => cut.FindAll("#athlete-listbox li").Count.ShouldBe(1));
        cut.Find("#athlete-listbox li").MouseDown();
    }

    private static Task CommitAsync(IRenderedComponent<MeetResultsEntryPage> cut, int participationId, Discipline discipline, int round, string value) =>
        cut.InvokeAsync(() => cut.Find($"#attempt-{participationId}-{(int)discipline}-{round}")
            .TriggerEventAsync("onattemptcommit", new AttemptCommitEventArgs { Value = value, Good = true }));

    private List<string> FocusedIds() =>
        _context.JSInterop.Invocations
            .Where(i => i.Identifier == "Blazor._internal.domWrapper.focus")
            .Select(i => i.Arguments[0].ShouldBeOfType<ElementReference>().Id)
            .ToList();

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private IRenderedComponent<MeetResultsEntryPage> RenderPage()
    {
        _api.UseInner(new MeetDetailsPageMockHandler(_participations));
        _api.Participations = _participations;
        HttpClient httpClient = new(_api) { BaseAddress = new Uri("http://localhost") };
        _context.Services.AddSingleton(httpClient);
        _context.Services.AddSingleton<TimeProvider>(new ManualTimeProvider());
        _context.AddAuthorization().SetRoles("Admin");
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        return _context.Render<MeetResultsEntryPage>(parameters => parameters.Add(p => p.Slug, "test-meet"));
    }

    private sealed class BarApi : DelegatingHandler
    {
        private static readonly AthleteSummary[] Athletes =
        [
            new("jon-jonsson", "Jón Jónsson", 2005, "M", ["junior", "open"], 3, "Ármann", true),
            new("gunnar", "Gunnar Gunnarsson", 1990, "M", ["open"], 3, "Óþekkt félag", true),
            new("sven-svensson", "Sven Svensson", 1990, "M", ["open"], 1, "Svíþjóð", true),
            new("petur-petursson", "Pétur Pétursson", 1990, "M", ["open"], 0, null, true),
        ];

        public List<string> Requests { get; } = [];

        public List<decimal> PostedBodyWeights { get; } = [];

        public List<string> PostedBodies { get; } = [];

        public HttpStatusCode PostStatus { get; set; } = HttpStatusCode.Created;

        public List<MeetParticipation> Participations { get; set; } = [];

        public List<string> AttemptWrites { get; } = [];

        public void UseInner(HttpMessageHandler inner) => InnerHandler = inner;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string path = request.RequestUri?.AbsolutePath ?? string.Empty;
            Requests.Add(request.RequestUri?.PathAndQuery ?? path);

            if (path.Equals("/athletes", StringComparison.Ordinal))
            {
                string search = request.RequestUri!.Query;
                return Json(Athletes.Where(a => search.Contains(Uri.EscapeDataString(a.Name[..3]), StringComparison.OrdinalIgnoreCase)));
            }

            if (path.Contains("/attempts/", StringComparison.Ordinal))
            {
                AttemptWrites.Add($"{request.Method} {path}");
                return new HttpResponseMessage(HttpStatusCode.NoContent);
            }

            // The row's own reload of its lifter fails; what it saved still reaches the page.
            if (request.Method == HttpMethod.Get && path.Contains("/participations/", StringComparison.Ordinal))
            {
                return new HttpResponseMessage(HttpStatusCode.NotFound);
            }

            if (request.Method == HttpMethod.Post && path.EndsWith("/participants", StringComparison.Ordinal))
            {
                string body = await request.Content!.ReadAsStringAsync(cancellationToken);
                AddParticipantCommand command = System.Text.Json.JsonSerializer.Deserialize<AddParticipantCommand>(body, System.Text.Json.JsonSerializerOptions.Web)!;
                PostedBodies.Add(body);
                PostedBodyWeights.Add(command.BodyWeight);

                if (PostStatus == HttpStatusCode.BadRequest)
                {
                    return new HttpResponseMessage(HttpStatusCode.BadRequest)
                    {
                        Content = JsonContent.Create(new ErrorResponse("Meets.NoMatchingWeightCategory", "No class")),
                    };
                }

                if (PostStatus != HttpStatusCode.Created)
                {
                    return new HttpResponseMessage(PostStatus);
                }

                int id = Participations.Count + 1;
                Participations.Add(MakeParticipation(id, Athletes.First(a => a.Slug == command.AthleteSlug).Name, command.AthleteSlug));
                return new HttpResponseMessage(HttpStatusCode.Created) { Content = JsonContent.Create(new AddParticipantResponse(id)) };
            }

            return await base.SendAsync(request, cancellationToken);
        }

        private static HttpResponseMessage Json<T>(T value) => new(HttpStatusCode.OK) { Content = JsonContent.Create(value) };
    }
}
