using System.Net;
using System.Net.Http.Json;

using AngleSharp.Dom;

using Bunit;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Clubs;
using KRAFT.Results.Contracts.Countries;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Web.Client.Features.Meets.Components.Entry;

using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Meets.Components.Entry;

public sealed class EntryTableTests : IDisposable
{
    private static readonly Discipline[] Powerlifting = [Discipline.Squat, Discipline.Bench, Discipline.Deadlift];

    private readonly BunitContext _context = new();
    private readonly FakeHttpHandler _http = new();
    private readonly HttpClient _httpClient;
    private readonly List<string> _errors = [];
    private int _changes;

    public EntryTableTests()
    {
        _httpClient = new HttpClient(_http) { BaseAddress = new Uri("http://localhost") };
        _context.Services.AddSingleton(_httpClient);
        _context.Services.AddSingleton<IConfiguration>(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ImageBaseUrl"] = "https://images.example.com" })
            .Build());
        _context.AddAuthorization().SetRoles("Admin");
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
    }

    [Fact]
    public void HasColumnsForClassPlaceNameClubEachDisciplineTotalPointsAndEdit()
    {
        // Act
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson")]);

        // Assert
        cut.FindAll("thead th").Select(th => th.TextContent.Trim()).ShouldBe(
            ["Flokkur", "Sæti", "Nafn", "Félag", "Hnébeygja", "Bekkpressa", "Réttstöðulyfta", "Samtala", "IPF stig", "Breyta"]);
    }

    [Fact]
    public void ShowsLandColumnWithFlag_AtInternationalMeet()
    {
        // Act
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson")], isInternational: true);

        // Assert
        cut.FindAll("thead th")[3].TextContent.ShouldBe("Land");
        cut.Find(".entry-club .country-flag").GetAttribute("title").ShouldBe("Ísland");
    }

    [Fact]
    public void ShowsClubShortName_WhenClubHasNoLogo()
    {
        // Act
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson") with { Club = "ÁRM", ClubSlug = "armann" }]);

        // Assert
        cut.Find(".entry-club").TextContent.ShouldContain("ÁRM");
        cut.FindAll(".entry-club .country-flag").ShouldBeEmpty();
    }

    [Fact]
    public void ShowsThreeFieldsForEachDisciplineOfTheMeet_WhenNoAttemptIsTyped()
    {
        // Act
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson"), Lifter(2, "Ari Arason")]);

        // Assert
        IReadOnlyList<IElement> fields = cut.FindAll("input.attempt-input");
        fields.Count.ShouldBe(18);
        fields.Select(f => f.Id).Distinct().Count().ShouldBe(18);
        cut.FindAll("input[aria-label='Jón Jónsson, Réttstöðulyfta, 3. tilraun']").Count.ShouldBe(1);
        cut.FindAll(".entry-lift-label").Count.ShouldBe(6);
    }

    [Fact]
    public void ShowsOnlyTheMeetsDisciplines_AtBenchOnlyMeet()
    {
        // Act
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson")], disciplines: [Discipline.Bench]);

        // Assert
        cut.FindAll("input.attempt-input").Select(f => f.GetAttribute("data-slot")).ShouldBe(["2-1", "2-2", "2-3"]);
    }

    [Fact]
    public void OrdersLiftersInAClassByIcelandicName_AndLabelsTheClassOnce()
    {
        // Act
        IRenderedComponent<EntryTable> cut = Render(
        [
            Lifter(1, "Þór Þórsson", rank: 1),
            Lifter(2, "Örn Arnarson", rank: 2),
            Lifter(3, "Bjarni Bjarnason", rank: 3),
            Lifter(4, "Ágúst Ágústsson", rank: 4),
            Lifter(5, "Ari Arason", rank: 5),
        ]);

        // Assert
        cut.FindAll(".entry-athlete").Select(a => a.TextContent).ShouldBe(
            ["Ari Arason", "Ágúst Ágústsson", "Bjarni Bjarnason", "Þór Þórsson", "Örn Arnarson"]);
        IElement label = cut.Find("th.entry-class");
        label.TextContent.ShouldBe("83 kg");
        label.GetAttribute("rowspan").ShouldBe("5");
    }

    [Fact]
    public void ListensOnlyForLeavingAField_NotForKeystrokes()
    {
        // Act
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson")]);

        // Assert
        IElement field = Field(cut, Discipline.Squat, 1);
        field.HasAttribute("blazor:oninput").ShouldBeFalse();
        field.HasAttribute("blazor:onchange").ShouldBeFalse();
        field.HasAttribute("blazor:onkeydown").ShouldBeFalse();
        field.HasAttribute("blazor:onattemptcommit").ShouldBeTrue();
    }

    [Fact]
    public async Task SavesGoodAttemptAndFormatsIt_WhenFieldIsLeftChanged()
    {
        // Arrange
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson")]);

        // Act
        await CommitAsync(cut, Discipline.Squat, 1, "200.5", good: true);

        // Assert
        _http.Writes.ShouldBe(["PUT /meets/1/participants/1/attempts/1/1 200.5 True"]);
        Field(cut, Discipline.Squat, 1).GetAttribute("value").ShouldBe("200,5");
        Field(cut, Discipline.Squat, 1).ClassList.ShouldContain("is-good");
    }

    [Fact]
    public async Task SavesTypedWeightWithBothDecimals_WhenItHasTwo()
    {
        // Arrange
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson")]);

        // Act
        await CommitAsync(cut, Discipline.Squat, 1, "102.25", good: true);

        // Assert
        _http.Writes.ShouldBe(["PUT /meets/1/participants/1/attempts/1/1 102.25 True"]);
        Field(cut, Discipline.Squat, 1).GetAttribute("value").ShouldBe("102,25");
    }

    [Fact]
    public async Task ShowsSavedWeightWithBothDecimals_AndDoesNotSaveItAgain_WhenAnotherRoundIsSaved()
    {
        // Arrange
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson", attempts: [new MeetAttempt(Discipline.Squat, 1, 102.25m, true)])]);

        // Act
        await CommitAsync(cut, Discipline.Squat, 2, "105", good: true);

        // Assert
        Field(cut, Discipline.Squat, 1).GetAttribute("value").ShouldBe("102,25");
        _http.Writes.ShouldBe(["PUT /meets/1/participants/1/attempts/1/2 105 True"]);
    }

    [Fact]
    public async Task SavesFailedAttemptStruckThrough_WhenLeftMarkedFailed()
    {
        // Arrange
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson")]);

        // Act
        await CommitAsync(cut, Discipline.Bench, 2, "120", good: false);

        // Assert
        _http.Writes.ShouldBe(["PUT /meets/1/participants/1/attempts/2/2 120 False"]);
        IElement field = Field(cut, Discipline.Bench, 2);
        field.ClassList.ShouldContain("is-failed");
        field.GetAttribute("value").ShouldBe("120,0");
        field.GetAttribute("data-good").ShouldBe("false");
    }

    [Fact]
    public async Task DeletesAttempt_WhenFilledFieldIsEmptied()
    {
        // Arrange
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson", attempts: [new MeetAttempt(Discipline.Squat, 1, 200m, true)])]);

        // Act
        await CommitAsync(cut, Discipline.Squat, 1, string.Empty, good: true);

        // Assert
        _http.Writes.ShouldBe(["DELETE /meets/1/participants/1/attempts/1/1"]);
        Field(cut, Discipline.Squat, 1).ClassList.ShouldContain("is-empty");
    }

    [Fact]
    public async Task SendsNothing_WhenEmptyFieldIsLeftEmpty()
    {
        // Arrange
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson")]);

        // Act
        await CommitAsync(cut, Discipline.Squat, 1, string.Empty, good: false);

        // Assert
        _http.Writes.ShouldBeEmpty();
    }

    [Fact]
    public async Task SendsALiftersSavesInOrder_WhenAnEarlierSaveIsStillRunning()
    {
        // Arrange
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson")]);
        TaskCompletionSource firstSave = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _http.HoldNextWrite = firstSave.Task;
        Task first = CommitAsync(cut, Discipline.Squat, 1, "200", good: true);

        // Act
        await CommitAsync(cut, Discipline.Squat, 2, "210", good: true);
        List<string> whileFirstRuns = [.. _http.Writes];
        firstSave.SetResult();
        await first;

        // Assert
        whileFirstRuns.ShouldBe(["PUT /meets/1/participants/1/attempts/1/1 200 True"]);
        await cut.WaitForAssertionAsync(() => _http.Writes.ShouldBe(
        [
            "PUT /meets/1/participants/1/attempts/1/1 200 True",
            "PUT /meets/1/participants/1/attempts/1/2 210 True",
        ]));
    }

    [Fact]
    public async Task KeepsTypedValueAndReportsError_WhenSaveFails()
    {
        // Arrange
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson", attempts: [new MeetAttempt(Discipline.Squat, 1, 200m, true)])]);
        _http.WriteStatus = HttpStatusCode.InternalServerError;

        // Act
        await CommitAsync(cut, Discipline.Squat, 1, "205", good: true);

        // Assert
        Field(cut, Discipline.Squat, 1).GetAttribute("value").ShouldBe("205,0");
        _errors.ShouldBe(["Villa kom upp. Reyndu aftur."]);
    }

    [Fact]
    public async Task KeepsTypedValueAndReportsError_WhenServerCannotBeReached()
    {
        // Arrange
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson")]);
        _http.ThrowOnWrite = true;

        // Act
        await CommitAsync(cut, Discipline.Squat, 1, "205", good: true);

        // Assert
        Field(cut, Discipline.Squat, 1).GetAttribute("value").ShouldBe("205,0");
        _errors.ShouldBe(["Villa kom upp. Reyndu aftur."]);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("0")]
    [InlineData("1,2,3")]
    public async Task ShowsUnreadableMessageAndSavesNothing_WhenValueIsNotAWeight(string typed)
    {
        // Arrange
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson")]);

        // Act
        await CommitAsync(cut, Discipline.Squat, 1, typed, good: true);

        // Assert
        _http.Writes.ShouldBeEmpty();
        IElement field = Field(cut, Discipline.Squat, 1);
        field.GetAttribute("aria-invalid").ShouldBe("true");
        field.GetAttribute("value").ShouldBe(typed);
        cut.Find($"#{field.GetAttribute("aria-describedby")}").TextContent.ShouldBe("Ekki gild þyngd");
    }

    [Fact]
    public async Task NamesTheEarlierRound_WhenWeightIsLowerThanIt()
    {
        // Arrange
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson", attempts: [new MeetAttempt(Discipline.Squat, 1, 210m, false)])]);

        // Act
        await CommitAsync(cut, Discipline.Squat, 2, "200", good: true);

        // Assert
        _http.Writes.ShouldBeEmpty();
        cut.Find(".entry-message").TextContent.ShouldBe("Lægra en 1. tilraun (210,0)");
        Field(cut, Discipline.Squat, 1).HasAttribute("aria-invalid").ShouldBeFalse();
    }

    [Fact]
    public async Task NamesTheLaterRound_WhenWeightIsHigherThanIt()
    {
        // Arrange
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson", attempts: [new MeetAttempt(Discipline.Bench, 3, 120m, true)])]);

        // Act
        await CommitAsync(cut, Discipline.Bench, 1, "125", good: true);

        // Assert
        _http.Writes.ShouldBeEmpty();
        cut.Find(".entry-message").TextContent.ShouldBe("Hærra en 3. tilraun (120,0)");
    }

    [Fact]
    public async Task SavesAWaitingField_WhenAChangeToAnotherRoundMakesItValid()
    {
        // Arrange
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson", attempts: [new MeetAttempt(Discipline.Squat, 1, 210m, true)])]);
        await CommitAsync(cut, Discipline.Squat, 2, "200", good: true);

        // Act
        await CommitAsync(cut, Discipline.Squat, 1, "190", good: true);

        // Assert
        _http.Writes.ShouldBe(
        [
            "PUT /meets/1/participants/1/attempts/1/1 190 True",
            "PUT /meets/1/participants/1/attempts/1/2 200 True",
        ]);
        cut.FindAll(".entry-message").ShouldBeEmpty();
    }

    [Fact]
    public void MarksSavedWeight_WhenItIsNotAMultipleOfTwoAndAHalfKilos()
    {
        // Act
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson", attempts: [new MeetAttempt(Discipline.Squat, 1, 201m, true)])]);

        // Assert
        IElement field = Field(cut, Discipline.Squat, 1);
        field.ParentElement!.ClassList.ShouldContain("has-warning");
        field.GetAttribute("data-warning").ShouldBe("Ekki margfeldi af 2,5 kg");
    }

    [Fact]
    public void MarksSavedWeightWithTheJump_WhenItIsMoreThanFiftyKilosAboveThePreviousRound()
    {
        // Act
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson", attempts: [new MeetAttempt(Discipline.Squat, 1, 100m, true), new MeetAttempt(Discipline.Squat, 2, 151m, true)])]);

        // Assert
        IElement field = Field(cut, Discipline.Squat, 2);
        field.ParentElement!.ClassList.ShouldContain("has-warning");
        field.GetAttribute("data-warning").ShouldBe("51,0 kg stökk frá síðustu tilraun");
        Field(cut, Discipline.Squat, 1).ParentElement!.ClassList.ShouldNotContain("has-warning");
    }

    [Fact]
    public async Task MarksNothing_WhileTheOddWeightIsNotSaved()
    {
        // Arrange
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson")]);
        _http.WriteStatus = HttpStatusCode.InternalServerError;

        // Act
        await CommitAsync(cut, Discipline.Squat, 1, "201", good: true);

        // Assert
        Field(cut, Discipline.Squat, 1).HasAttribute("data-warning").ShouldBeFalse();
    }

    [Fact]
    public void ShowsOut_WhenAllThreeRoundsOfADisciplineFailed()
    {
        // Act
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson", disqualified: true, attempts: [new MeetAttempt(Discipline.Bench, 1, 100m, false), new MeetAttempt(Discipline.Bench, 2, 100m, false), new MeetAttempt(Discipline.Bench, 3, 100m, false)])]);

        // Assert
        cut.Find(".entry-out").TextContent.ShouldBe("Úr leik");
    }

    [Fact]
    public void ShowsOut_WhenLifterIsBannedOnMeetDate()
    {
        // Act
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson", disqualified: true, total: 500m) with { BannedOnMeetDate = true }]);

        // Assert
        cut.Find(".entry-out").TextContent.ShouldBe("Úr leik");
        cut.Find(".entry-total").TextContent.ShouldBe("–");
    }

    [Fact]
    public void ShowsNoOut_WhenFailedRoundsStillLeaveAnEmptyField()
    {
        // Act
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson", disqualified: true, attempts: [new MeetAttempt(Discipline.Bench, 1, 100m, false), new MeetAttempt(Discipline.Bench, 2, 100m, false)])]);

        // Assert
        cut.FindAll(".entry-out").ShouldBeEmpty();
        cut.Find(".entry-place").TextContent.Trim().ShouldBe("–");
    }

    [Fact]
    public async Task ShowsOut_WhenThirdFailedRoundIsSaved()
    {
        // Arrange
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson", attempts: [new MeetAttempt(Discipline.Bench, 1, 100m, false), new MeetAttempt(Discipline.Bench, 2, 100m, false)])]);

        // Act
        await CommitAsync(cut, Discipline.Bench, 3, "100", good: false);

        // Assert
        cut.Find(".entry-out").TextContent.ShouldBe("Úr leik");
    }

    [Fact]
    public void ShowsPlaceTotalAndPoints_WhenLifterHasATotal()
    {
        // Act
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson", rank: 4, total: 612.5m) with { IpfPoints = 80.12m }]);

        // Assert
        cut.Find(".entry-place").TextContent.Trim().ShouldBe("4");
        cut.Find(".entry-total").TextContent.ShouldBe("612,5");
        cut.Find("td.entry-points").TextContent.ShouldBe("80,12");
    }

    [Fact]
    public async Task UpdatesPlaceInItsColumnWithoutMovingTheRow_WhenASaveChangesThePlace()
    {
        // Arrange
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Anna Önnudóttir", rank: 1, total: 300m), Lifter(2, "Birna Birnudóttir", rank: 2, total: 290m)]);
        _http.Refreshed = Lifter(2, "Birna Birnudóttir", rank: 1, total: 310m, attempts: [new MeetAttempt(Discipline.Deadlift, 3, 130m, true)]);

        // Act
        await CommitAsync(cut, Discipline.Deadlift, 3, "130", good: true, participationId: 2);

        // Assert
        cut.FindAll(".entry-athlete").Select(a => a.TextContent).ShouldBe(["Anna Önnudóttir", "Birna Birnudóttir"]);
        cut.FindAll(".entry-row")[1].QuerySelector(".entry-total")!.TextContent.ShouldBe("310,0");
        cut.FindAll(".entry-row")[1].QuerySelector(".medal-badge")!.TextContent.ShouldBe("1");
    }

    [Fact]
    public async Task SendsOnePatchAndReloadsTheTable_WhenEditDialogIsSaved()
    {
        // Arrange
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson")]);
        await cut.Find("button.btn-edit-participant").ClickAsync(new MouseEventArgs());

        // Act
        await cut.Find(".edit-participant-dialog form").SubmitAsync();

        // Assert
        _http.Writes.ShouldBe(["PATCH /meets/1/participations/1"]);
        _changes.ShouldBe(1);
        cut.FindAll(".edit-participant-dialog .edit-dialog-error").ShouldBeEmpty();
    }

    [Fact]
    public async Task ShowsErrorInTheDialogAndKeepsTheTable_WhenEditSaveFails()
    {
        // Arrange
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson")]);
        await cut.Find("button.btn-edit-participant").ClickAsync(new MouseEventArgs());
        _http.WriteStatus = HttpStatusCode.BadRequest;

        // Act
        await cut.Find(".edit-participant-dialog form").SubmitAsync();

        // Assert
        cut.Find(".edit-participant-dialog .edit-dialog-error").TextContent.ShouldBe("Villa kom upp. Reyndu aftur síðar.");
        _changes.ShouldBe(0);
    }

    [Fact]
    public async Task DeletesTheLifterAndReloadsTheTable_WhenRemoveIsClickedTwice()
    {
        // Arrange
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson")]);
        await cut.Find("button.btn-edit-participant").ClickAsync(new MouseEventArgs());

        // Act
        await cut.Find(".edit-dialog-remove").ClickAsync(new MouseEventArgs());
        List<string> afterFirstClick = [.. _http.Writes];
        await cut.Find(".edit-dialog-remove").ClickAsync(new MouseEventArgs());

        // Assert
        afterFirstClick.ShouldBeEmpty();
        _http.Writes.ShouldBe(["DELETE /meets/1/participants/1"]);
        _changes.ShouldBe(1);
    }

    [Fact]
    public async Task ShowsErrorInTheDialogAndKeepsTheTable_WhenRemoveCannotReachTheServer()
    {
        // Arrange
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson")]);
        await cut.Find("button.btn-edit-participant").ClickAsync(new MouseEventArgs());
        _http.ThrowOnWrite = true;

        // Act
        await cut.Find(".edit-dialog-remove").ClickAsync(new MouseEventArgs());
        await cut.Find(".edit-dialog-remove").ClickAsync(new MouseEventArgs());

        // Assert
        cut.Find(".edit-participant-dialog .edit-dialog-error").TextContent.ShouldBe("Villa kom upp. Reyndu aftur síðar.");
        _changes.ShouldBe(0);
    }

    public void Dispose()
    {
        _context.Dispose();
        _httpClient.Dispose();
        _http.Dispose();
    }

    private static IElement Field(IRenderedComponent<EntryTable> cut, Discipline discipline, int round, int participationId = 1) =>
        cut.Find($"#attempt-{participationId}-{(int)discipline}-{round}");

    private static Task CommitAsync(IRenderedComponent<EntryTable> cut, Discipline discipline, int round, string value, bool good, int participationId = 1) =>
        cut.InvokeAsync(() => Field(cut, discipline, round, participationId)
            .TriggerEventAsync("onattemptcommit", new AttemptCommitEventArgs { Value = value, Good = good }));

    private static MeetParticipation Lifter(
        int participationId,
        string athlete,
        int rank = 0,
        decimal total = 0m,
        bool disqualified = false,
        IEnumerable<MeetAttempt>? attempts = null) =>
        new(
            ParticipationId: participationId,
            MeetId: 1,
            Rank: rank,
            Athlete: athlete,
            AthleteSlug: $"athlete-{participationId}",
            Gender: "Karlar",
            YearOfBirth: 1990,
            AgeCategory: "Opinn flokkur",
            AgeCategorySlug: "open",
            WeightCategory: "83",
            Club: string.Empty,
            ClubSlug: string.Empty,
            ClubLogoImageFilename: null,
            Country: new ParticipationCountry("ISL", "IS", "Ísland"),
            BodyWeight: 82.5m,
            Total: total,
            IpfPoints: 0m,
            Disqualified: disqualified,
            Attempts: attempts ?? []);

    private IRenderedComponent<EntryTable> Render(
        List<MeetParticipation> lifters,
        bool isInternational = false,
        IReadOnlyList<Discipline>? disciplines = null) =>
        _context.Render<EntryTable>(p => p
            .Add(c => c.Participations, lifters)
            .Add(c => c.Disciplines, disciplines ?? Powerlifting)
            .Add(c => c.IsInternational, isInternational)
            .Add(c => c.OnSaveError, (string message) => _errors.Add(message))
            .Add(c => c.OnParticipantChanged, () => _changes++));

    private sealed class FakeHttpHandler : HttpMessageHandler
    {
        public List<string> Writes { get; } = [];

        public HttpStatusCode WriteStatus { get; set; } = HttpStatusCode.NoContent;

        public bool ThrowOnWrite { get; set; }

        public Task? HoldNextWrite { get; set; }

        public MeetParticipation? Refreshed { get; set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string path = request.RequestUri!.AbsolutePath;

            if (path == "/teams/options")
            {
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new List<ClubOption>()) };
            }

            if (request.Method == HttpMethod.Get)
            {
                return Refreshed is null
                    ? new HttpResponseMessage(HttpStatusCode.NotFound)
                    : new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(Refreshed) };
            }

            string body = string.Empty;
            if (request.Content is not null && path.Contains("/attempts/", StringComparison.Ordinal))
            {
                RecordAttemptCommand? command = await request.Content.ReadFromJsonAsync<RecordAttemptCommand>(cancellationToken);
                body = $" {command!.Weight.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)} {command.Good}";
            }

            Writes.Add($"{request.Method} {path}{body}");

            if (HoldNextWrite is { } hold)
            {
                HoldNextWrite = null;
                await hold;
            }

            if (ThrowOnWrite)
            {
                throw new HttpRequestException("Connection refused");
            }

            return new HttpResponseMessage(WriteStatus);
        }
    }
}
