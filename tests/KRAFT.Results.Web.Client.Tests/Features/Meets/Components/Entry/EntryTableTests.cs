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
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Meets.Components.Entry;

public sealed class EntryTableTests : IDisposable
{
    private static readonly Discipline[] Powerlifting = [Discipline.Squat, Discipline.Bench, Discipline.Deadlift];

    private readonly BunitContext _context = new();
    private readonly FakeHttpHandler _http = new();
    private readonly HttpClient _httpClient;
    private readonly ManualTimeProvider _time = new();
    private readonly CapturingLogger _logger = new();
    private readonly List<MeetParticipation> _savedLifters = [];
    private int _changes;

    public EntryTableTests()
    {
        _httpClient = new HttpClient(_http) { BaseAddress = new Uri("http://localhost") };
        _context.Services.AddSingleton(_httpClient);
        _context.Services.AddSingleton<TimeProvider>(_time);
        _context.Services.AddSingleton<ILogger<EntryRow>>(_logger);
        _context.Services.AddSingleton<IConfiguration>(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ImageBaseUrl"] = "https://images.example.com" })
            .Build());
        _context.AddAuthorization().SetRoles("Admin");
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
    }

    public static TheoryData<Exception, string> RequestFailures => new()
    {
        { new HttpRequestException("Connection refused"), "NetworkError" },
        { new TaskCanceledException("The request timed out."), "Timeout" },
        { new JSDisconnectedException("The circuit has disconnected."), "SessionExpired" },
    };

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
        await Eventually.AssertAsync(() => _http.Writes.ShouldBe(
        [
            "PUT /meets/1/participants/1/attempts/1/1 200 True",
            "PUT /meets/1/participants/1/attempts/1/2 210 True",
        ]));
    }

    [Fact]
    public async Task KeepsTypedValueAndMarksItUnsaved_WhenSaveFails()
    {
        // Arrange
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson", attempts: [new MeetAttempt(Discipline.Squat, 1, 200m, true)])]);
        _http.WriteStatus = HttpStatusCode.InternalServerError;

        // Act
        _ = CommitAsync(cut, Discipline.Squat, 1, "205", good: true);

        // Assert
        await cut.WaitForAssertionAsync(() => Field(cut, Discipline.Squat, 1).ClassList.ShouldContain("is-unsaved"));
        IElement field = Field(cut, Discipline.Squat, 1);
        field.GetAttribute("value").ShouldBe("205,0");
        field.GetAttribute("data-unsaved").ShouldBe("Ekki vistað enn");
    }

    [Fact]
    public async Task KeepsTypedValueAndMarksItUnsaved_WhenServerCannotBeReached()
    {
        // Arrange
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson")]);
        _http.ThrowOnWrite = true;

        // Act
        _ = CommitAsync(cut, Discipline.Squat, 1, "205", good: true);

        // Assert
        await cut.WaitForAssertionAsync(() => Field(cut, Discipline.Squat, 1).ClassList.ShouldContain("is-unsaved"));
        Field(cut, Discipline.Squat, 1).GetAttribute("value").ShouldBe("205,0");
    }

    [Fact]
    public async Task RetriesTheSave_WhenTheRequestTimesOut()
    {
        // Arrange
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson")]);
        _http.TimeOutNextWrites = 1;

        // Act
        _ = CommitAsync(cut, Discipline.Squat, 1, "205", good: true);
        await WaitForRetryTimerAsync();
        _time.Advance(TimeSpan.FromSeconds(5));

        // Assert
        await Eventually.AssertAsync(() => _http.Writes.Count.ShouldBe(2));
        await cut.WaitForAssertionAsync(() => Field(cut, Discipline.Squat, 1).ClassList.ShouldNotContain("is-unsaved"));
    }

    [Fact]
    public async Task RetriesThreeTimesWithGrowingDelays_WhenTheServerKeepsFailing()
    {
        // Arrange
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson")]);
        _http.WriteStatus = HttpStatusCode.ServiceUnavailable;
        _ = CommitAsync(cut, Discipline.Squat, 1, "205", good: true);
        List<int> writesBeforeEachDelayEnds = [];

        // Act: each delay is its base of 1, 2 or 4 seconds, give or take 20 %.
        foreach (double seconds in new[] { 1d, 2d, 4d })
        {
            await WaitForRetryTimerAsync();
            int before = _http.Writes.Count;
            _time.Advance(TimeSpan.FromSeconds(seconds * 0.79));
            writesBeforeEachDelayEnds.Add(_http.Writes.Count - before);
            _time.Advance(TimeSpan.FromSeconds(seconds * 0.42));
            await Eventually.AssertAsync(() => _http.Writes.Count.ShouldBe(before + 1));
        }

        // Assert
        writesBeforeEachDelayEnds.ShouldBe([0, 0, 0]);
        await Eventually.AssertAsync(() => _http.Writes.Count.ShouldBe(4));
        await Eventually.AssertAsync(() => _time.ActiveTimerCount.ShouldBe(0));
        Field(cut, Discipline.Squat, 1).ClassList.ShouldContain("is-unsaved");
    }

    [Fact]
    public async Task SavesAndClearsTheMark_WhenARetrySucceeds()
    {
        // Arrange
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson")]);
        _http.FailNextWrites = 1;
        _ = CommitAsync(cut, Discipline.Squat, 1, "205", good: true);
        await WaitForRetryTimerAsync();

        // Act
        _time.Advance(TimeSpan.FromSeconds(5));

        // Assert
        await cut.WaitForAssertionAsync(() => Field(cut, Discipline.Squat, 1).ClassList.ShouldNotContain("is-unsaved"));
        Field(cut, Discipline.Squat, 1).HasAttribute("data-unsaved").ShouldBeFalse();
        _http.Writes.ShouldBe(
        [
            "PUT /meets/1/participants/1/attempts/1/1 205 True",
            "PUT /meets/1/participants/1/attempts/1/1 205 True",
        ]);
    }

    [Fact]
    public async Task SavesTheAttemptWithARetry_WhenAnotherRequestStoredItAtTheSameTime()
    {
        // Arrange
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson")]);
        _http.WriteStatus = HttpStatusCode.Conflict;
        _http.WriteError = new ErrorResponse(ErrorCodes.MeetsAttemptChanged, "Another request stored the attempt at the same time.");
        _ = CommitAsync(cut, Discipline.Squat, 1, "205", good: true);
        await WaitForRetryTimerAsync(cut);
        bool hadMessage = cut.FindAll(".entry-message").Any(m => m.TextContent == "Villa kom upp. Reyndu aftur síðar.");
        _http.WriteStatus = HttpStatusCode.NoContent;

        // Act
        _time.Advance(TimeSpan.FromSeconds(5));

        // Assert
        await cut.WaitForAssertionAsync(() => Field(cut, Discipline.Squat, 1).ClassList.ShouldNotContain("is-unsaved"));
        hadMessage.ShouldBeFalse();
        _http.Writes.ShouldBe(
        [
            "PUT /meets/1/participants/1/attempts/1/1 205 True",
            "PUT /meets/1/participants/1/attempts/1/1 205 True",
        ]);
    }

    [Fact]
    public async Task RetriesAFailedDelete()
    {
        // Arrange
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson", attempts: [new MeetAttempt(Discipline.Squat, 1, 200m, true)])]);
        _http.FailNextWrites = 1;
        _ = CommitAsync(cut, Discipline.Squat, 1, string.Empty, good: true);
        await WaitForRetryTimerAsync();

        // Act
        _time.Advance(TimeSpan.FromSeconds(5));

        // Assert
        await Eventually.AssertAsync(() => _http.Writes.ShouldBe(
        [
            "DELETE /meets/1/participants/1/attempts/1/1",
            "DELETE /meets/1/participants/1/attempts/1/1",
        ]));
        await cut.WaitForAssertionAsync(() => Field(cut, Discipline.Squat, 1).ClassList.ShouldNotContain("is-unsaved"));
    }

    [Fact]
    public async Task SendsTheNewestValue_WhenAFailedFieldIsEditedWhileItsRetryWaits()
    {
        // Arrange
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson")]);
        _http.FailNextWrites = 1;
        _ = CommitAsync(cut, Discipline.Squat, 1, "205", good: true);
        await WaitForRetryTimerAsync();

        // Act
        await CommitAsync(cut, Discipline.Squat, 1, "207,5", good: true);
        _time.Advance(TimeSpan.FromSeconds(5));

        // Assert
        await cut.WaitForAssertionAsync(() => Field(cut, Discipline.Squat, 1).ClassList.ShouldNotContain("is-unsaved"));
        _http.Writes.ShouldBe(
        [
            "PUT /meets/1/participants/1/attempts/1/1 205 True",
            "PUT /meets/1/participants/1/attempts/1/1 207.5 True",
        ]);
    }

    [Fact]
    public async Task KeepsTheMark_WhenAFailedFieldIsEditedWhileItsRetryWaits()
    {
        // Arrange
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson")]);
        _http.FailNextWrites = 1;
        _ = CommitAsync(cut, Discipline.Squat, 1, "205", good: true);
        await WaitForRetryTimerAsync();

        // Act
        await CommitAsync(cut, Discipline.Squat, 1, "207,5", good: true);

        // Assert
        Field(cut, Discipline.Squat, 1).ClassList.ShouldContain("is-unsaved");
        _http.Writes.Count.ShouldBe(1);
    }

    [Fact]
    public async Task KeepsTheLiftersSaveOrder_WhileARetryWaits()
    {
        // Arrange
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson")]);
        _http.FailNextWrites = 1;
        _ = CommitAsync(cut, Discipline.Squat, 1, "200", good: true);
        await WaitForRetryTimerAsync();

        // Act
        await CommitAsync(cut, Discipline.Squat, 2, "210", good: true);
        List<string> whileRetryWaits = [.. _http.Writes];
        _time.Advance(TimeSpan.FromSeconds(5));

        // Assert
        whileRetryWaits.ShouldBe(["PUT /meets/1/participants/1/attempts/1/1 200 True"]);
        await Eventually.AssertAsync(() => _http.Writes.ShouldBe(
        [
            "PUT /meets/1/participants/1/attempts/1/1 200 True",
            "PUT /meets/1/participants/1/attempts/1/1 200 True",
            "PUT /meets/1/participants/1/attempts/1/2 210 True",
        ]));
    }

    [Fact]
    public async Task ShowsOutOfOrderMessageUnderTheFieldAndDoesNotRetry_WhenServerRejectsTheOrder()
    {
        // Arrange
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson")]);
        _http.WriteStatus = HttpStatusCode.BadRequest;
        _http.WriteError = new ErrorResponse("Meets.AttemptOutOfOrder", "Attempt weight must not decrease from a previous round or increase beyond a later round.");

        // Act
        await CommitAsync(cut, Discipline.Squat, 1, "205", good: true);

        // Assert
        IElement field = Field(cut, Discipline.Squat, 1);
        cut.Find($"#{field.GetAttribute("aria-describedby")}").TextContent.ShouldBe("Tilraunin er ekki í réttri röð");
        field.ClassList.ShouldContain("is-unsaved");
        field.GetAttribute("value").ShouldBe("205,0");
        _http.Writes.Count.ShouldBe(1);
        _time.ActiveTimerCount.ShouldBe(0);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.Conflict)]
    public async Task ShowsGeneralMessageAndDoesNotRetry_WhenServerRejectsTheValueOtherwise(HttpStatusCode status)
    {
        // Arrange
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson")]);
        _http.WriteStatus = status;
        _http.WriteError = new ErrorResponse("Meets.ParticipationNotFound", "Participation was not found.");

        // Act
        await CommitAsync(cut, Discipline.Squat, 1, "205", good: true);

        // Assert
        cut.Find(".entry-message").TextContent.ShouldBe("Villa kom upp. Reyndu aftur síðar.");
        Field(cut, Discipline.Squat, 1).ClassList.ShouldContain("is-unsaved");
        _http.Writes.Count.ShouldBe(1);
        _time.ActiveTimerCount.ShouldBe(0);
    }

    [Fact]
    public async Task ShowsGeneralMessage_WhenRejectionHasNoReadableBody()
    {
        // Arrange
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson")]);
        _http.WriteStatus = HttpStatusCode.BadRequest;

        // Act
        await CommitAsync(cut, Discipline.Squat, 1, "205", good: true);

        // Assert
        cut.Find(".entry-message").TextContent.ShouldBe("Villa kom upp. Reyndu aftur síðar.");
    }

    [Fact]
    public async Task NeitherRetriesNorShowsAMessage_WhenTheSessionHasExpired()
    {
        // Arrange
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson")]);
        _http.WriteStatus = HttpStatusCode.Unauthorized;

        // Act
        await CommitAsync(cut, Discipline.Squat, 1, "205", good: true);

        // Assert
        cut.FindAll(".entry-message").ShouldBeEmpty();
        _http.Writes.Count.ShouldBe(1);
        _time.ActiveTimerCount.ShouldBe(0);
    }

    [Fact]
    public async Task ClearsTheMessageAndTheMark_WhenTheRejectedFieldIsEditedAndSaved()
    {
        // Arrange
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson")]);
        _http.WriteStatus = HttpStatusCode.BadRequest;
        await CommitAsync(cut, Discipline.Squat, 1, "205", good: true);
        _http.WriteStatus = HttpStatusCode.NoContent;

        // Act
        await CommitAsync(cut, Discipline.Squat, 1, "200", good: true);

        // Assert
        cut.FindAll(".entry-message").ShouldBeEmpty();
        Field(cut, Discipline.Squat, 1).ClassList.ShouldNotContain("is-unsaved");
    }

    [Fact]
    public async Task StopsWaitingToRetry_WhenTheTableIsRemoved()
    {
        // Arrange
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson")]);
        _http.WriteStatus = HttpStatusCode.InternalServerError;
        _ = CommitAsync(cut, Discipline.Squat, 1, "205", good: true);
        await WaitForRetryTimerAsync();

        // Act
        await _context.DisposeComponentsAsync();

        // Assert
        _time.ActiveTimerCount.ShouldBe(0);
        _http.Writes.Count.ShouldBe(1);
    }

    [Fact]
    public async Task CompletesDisposalOnlyAfterTheAnswer_WhenTheTableIsRemovedWhileASaveIsOnItsWay()
    {
        // Arrange
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson")]);
        TaskCompletionSource answer = HoldNextWrite();
        Task commit = CommitAsync(cut, Discipline.Squat, 1, "205", good: true);

        // Act
        Task disposal = _context.DisposeComponentsAsync();
        bool completedBeforeTheAnswer = disposal.IsCompleted;
        answer.SetResult();
        await disposal;
        await commit;

        // Assert
        completedBeforeTheAnswer.ShouldBeFalse();
        _logger.Entries.ShouldBeEmpty();
    }

    [Fact]
    public async Task ReportsTheSavedAttemptWithoutReloadingTheLifter_WhenTheTableIsRemovedWhileASaveIsOnItsWay()
    {
        // Arrange
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson")]);
        TaskCompletionSource answer = HoldNextWrite();
        _ = CommitAsync(cut, Discipline.Squat, 1, "205", good: true);

        // Act
        Task disposal = _context.DisposeComponentsAsync();
        answer.SetResult();
        await disposal;

        // Assert
        _savedLifters.ShouldHaveSingleItem().Attempts.ShouldBe([new MeetAttempt(Discipline.Squat, 1, 205m, true)]);
        _http.Reads.ShouldBe(0);
    }

    [Fact]
    public async Task ReportsTheSavedAttempt_WhenTheTableIsRemovedWhileTheLifterIsReloaded()
    {
        // Arrange
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson")]);
        TaskCompletionSource neverAnswered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _http.HoldNextRead = neverAnswered.Task;
        _ = CommitAsync(cut, Discipline.Squat, 1, "205", good: true);
        await Eventually.AssertAsync(() => _http.Reads.ShouldBe(1));

        // Act
        await _context.DisposeComponentsAsync();

        // Assert
        _savedLifters.ShouldHaveSingleItem().Attempts.ShouldBe([new MeetAttempt(Discipline.Squat, 1, 205m, true)]);
        _logger.Entries.ShouldBeEmpty();
    }

    [Fact]
    public async Task ReportsTheSavedAttempt_WhenTheBrowserIsGoneWhileTheLifterIsReloaded()
    {
        // Arrange
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson")]);
        _http.ReadException = new JSDisconnectedException("The circuit has disconnected.");

        // Act
        await CommitAsync(cut, Discipline.Squat, 1, "205", good: true);

        // Assert
        _savedLifters.ShouldHaveSingleItem().Attempts.ShouldBe([new MeetAttempt(Discipline.Squat, 1, 205m, true)]);
    }

    [Fact]
    public async Task SendsNoWaitingRound_WhenTheTableIsRemovedWhileTheRoundBeforeItIsOnItsWay()
    {
        // Arrange
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson", attempts: SavedSquats(200m, 210m))]);
        await CommitAsync(cut, Discipline.Squat, 1, "215", good: true);
        TaskCompletionSource answer = HoldNextWrite();
        Task commit = CommitAsync(cut, Discipline.Squat, 2, "220", good: true);

        // Act
        Task disposal = _context.DisposeComponentsAsync();
        answer.SetResult();
        await disposal;
        await commit;

        // Assert
        _http.Writes.ShouldBe(["PUT /meets/1/participants/1/attempts/1/2 220 True"]);
    }

    [Fact]
    public async Task SendsNoQueuedSave_WhenTheTableIsRemovedWhileAnEarlierSaveIsOnItsWay()
    {
        // Arrange
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson")]);
        TaskCompletionSource answer = HoldNextWrite();
        Task commit = CommitAsync(cut, Discipline.Squat, 1, "205", good: true);
        await CommitAsync(cut, Discipline.Bench, 1, "120", good: true);

        // Act
        Task disposal = _context.DisposeComponentsAsync();
        answer.SetResult();
        await disposal;
        await commit;

        // Assert
        _http.Writes.ShouldBe(["PUT /meets/1/participants/1/attempts/1/1 205 True"]);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError, "500")]
    [InlineData(HttpStatusCode.BadRequest, "400")]
    public async Task LogsTheFailureOnceAndDoesNotRetry_WhenTheTableIsRemovedBeforeTheServerRefusesTheSave(HttpStatusCode status, string failure)
    {
        // Arrange
        IRenderedComponent<EntryTable> cut = Render([Lifter(7, "Jón Jónsson")]);
        _http.WriteStatus = status;
        TaskCompletionSource answer = HoldNextWrite();
        Task commit = CommitAsync(cut, Discipline.Bench, 2, "205", good: true, participationId: 7);

        // Act
        Task disposal = _context.DisposeComponentsAsync();
        answer.SetResult();
        await disposal;
        await commit;

        // Assert
        _http.Writes.Count.ShouldBe(1);
        _time.ActiveTimerCount.ShouldBe(0);
        _savedLifters.ShouldBeEmpty();
        ShouldHaveLoggedOnce(participationId: 7, Discipline.Bench, round: 2, failure);
    }

    [Theory]
    [MemberData(nameof(RequestFailures))]
    public async Task LogsTheFailureOnceAndDisposesWithoutThrowing_WhenTheTableIsRemovedBeforeTheRequestThrows(Exception exception, string failure)
    {
        // Arrange
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson")]);
        _http.WriteException = exception;
        TaskCompletionSource answer = HoldNextWrite();
        Task commit = CommitAsync(cut, Discipline.Squat, 1, "205", good: true);

        // Act
        Task disposal = _context.DisposeComponentsAsync();
        answer.SetResult();
        await Should.NotThrowAsync(disposal);
        await commit;

        // Assert
        _http.Writes.Count.ShouldBe(1);
        ShouldHaveLoggedOnce(participationId: 1, Discipline.Squat, round: 1, failure);
    }

    [Fact]
    public async Task NeitherRetriesNorShowsAMessageNorLogs_WhenTheBrowserIsGoneButTheTableIsNotYetRemoved()
    {
        // Arrange
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson")]);
        _http.WriteException = new JSDisconnectedException("The circuit has disconnected.");

        // Act
        await CommitAsync(cut, Discipline.Squat, 1, "205", good: true);

        // Assert
        _http.Writes.Count.ShouldBe(1);
        _time.ActiveTimerCount.ShouldBe(0);
        cut.FindAll(".entry-message").ShouldBeEmpty();
        _logger.Entries.ShouldBeEmpty();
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
    public async Task SavesTheLaterRoundFirst_WhenTwoRaisedRoundsWouldBeOutOfOrderAgainstTheSavedOnes()
    {
        // Arrange
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson", attempts: SavedSquats(200m, 210m))]);
        await CommitAsync(cut, Discipline.Squat, 1, "215", good: true);

        // Act
        await CommitAsync(cut, Discipline.Squat, 2, "220", good: true);

        // Assert
        await Eventually.AssertAsync(() => _http.Writes.ShouldBe(
        [
            "PUT /meets/1/participants/1/attempts/1/2 220 True",
            "PUT /meets/1/participants/1/attempts/1/1 215 True",
        ]));
        await cut.WaitForAssertionAsync(() => cut.FindAll(".attempt-input.is-unsaved").ShouldBeEmpty());
        cut.FindAll(".entry-message").ShouldBeEmpty();
    }

    [Fact]
    public async Task DeletesTheEmptiedRoundFirst_WhenAnEarlierRoundIsRaisedAboveItsSavedWeight()
    {
        // Arrange
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson", attempts: SavedSquats(200m, 210m))]);
        await CommitAsync(cut, Discipline.Squat, 1, "215", good: true);

        // Act
        await CommitAsync(cut, Discipline.Squat, 2, string.Empty, good: true);

        // Assert
        await Eventually.AssertAsync(() => _http.Writes.ShouldBe(
        [
            "DELETE /meets/1/participants/1/attempts/1/2",
            "PUT /meets/1/participants/1/attempts/1/1 215 True",
        ]));
        await cut.WaitForAssertionAsync(() => cut.FindAll(".attempt-input.is-unsaved").ShouldBeEmpty());
        cut.FindAll(".entry-message").ShouldBeEmpty();
    }

    [Fact]
    public async Task SendsNothingAndNamesOnlyTheTypedOrderError_WhenTheWaitingRoundsCannotBeReached()
    {
        // Arrange
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson", attempts: SavedSquats(200m, 210m, 220m))]);
        await CommitAsync(cut, Discipline.Squat, 1, "215", good: true);

        // Act
        await CommitAsync(cut, Discipline.Squat, 2, "225", good: true);

        // Assert
        _http.Writes.ShouldBeEmpty();
        cut.Find(".entry-message").TextContent.ShouldBe("Hærra en 3. tilraun (220,0)");
        IElement first = Field(cut, Discipline.Squat, 1);
        first.HasAttribute("aria-invalid").ShouldBeFalse();
        first.HasAttribute("aria-describedby").ShouldBeFalse();
        Field(cut, Discipline.Squat, 2).GetAttribute("aria-invalid").ShouldBe("true");
    }

    [Fact]
    public async Task SavesEveryWaitingRoundFromTheHighest_WhenTheLastRoundIsRaisedAboveThem()
    {
        // Arrange
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson", attempts: SavedSquats(200m, 210m, 220m))]);
        await CommitAsync(cut, Discipline.Squat, 1, "215", good: true);
        await CommitAsync(cut, Discipline.Squat, 2, "225", good: true);

        // Act
        await CommitAsync(cut, Discipline.Squat, 3, "230", good: true);

        // Assert
        await Eventually.AssertAsync(() => _http.Writes.ShouldBe(
        [
            "PUT /meets/1/participants/1/attempts/1/3 230 True",
            "PUT /meets/1/participants/1/attempts/1/2 225 True",
            "PUT /meets/1/participants/1/attempts/1/1 215 True",
        ]));
        await cut.WaitForAssertionAsync(() => cut.FindAll(".attempt-input.is-unsaved").ShouldBeEmpty());
        cut.FindAll(".entry-message").ShouldBeEmpty();
    }

    [Fact]
    public async Task SendsNothingForTheWaitingRound_WhenTheRoundBeforeItUsesUpItsRetries()
    {
        // Arrange
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson", attempts: SavedSquats(200m, 210m))]);
        await CommitAsync(cut, Discipline.Squat, 1, "215", good: true);
        _http.WriteStatus = HttpStatusCode.InternalServerError;

        // Act
        _ = CommitAsync(cut, Discipline.Squat, 2, "220", good: true);
        for (int retry = 0; retry < 3; retry++)
        {
            await WaitForRetryTimerAsync();
            _time.Advance(TimeSpan.FromSeconds(5));
        }

        // Assert
        await Eventually.AssertAsync(() => _http.Writes.Count.ShouldBe(4));
        await Eventually.AssertAsync(() => _time.ActiveTimerCount.ShouldBe(0));
        _http.Writes.ShouldAllBe(w => w == "PUT /meets/1/participants/1/attempts/1/2 220 True");
        Field(cut, Discipline.Squat, 1).ClassList.ShouldNotContain("is-unsaved");
        Field(cut, Discipline.Squat, 2).ClassList.ShouldContain("is-unsaved");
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

        // Act: the save waits to be retried, so the commit is not awaited.
        _ = CommitAsync(cut, Discipline.Squat, 1, "201", good: true);

        // Assert
        await cut.WaitForAssertionAsync(() => Field(cut, Discipline.Squat, 1).ClassList.ShouldContain("is-unsaved"));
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
    public async Task ShowsRegisteredClassInTheDialog_WhenBodyWeightLeavesRegisteredClass()
    {
        // Arrange
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson") with { BodyWeight = 82.45m, RegisteredWeightCategory = "74" }]);
        await cut.Find("button.btn-edit-participant").ClickAsync(new MouseEventArgs());
        _http.WriteStatus = HttpStatusCode.Conflict;
        _http.WriteError = new ErrorResponse(ErrorCodes.MeetsOutsideRegisteredWeightClass, "Outside the registered class.");

        // Act
        await cut.Find(".edit-participant-dialog form").SubmitAsync();

        // Assert
        cut.Find(".edit-participant-dialog .edit-dialog-error").TextContent.ShouldBe("82,45 kg er utan 74 kg flokks");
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

    [Fact]
    public void ShowsThePlaceAsANumericField_WhenPlacesAreTyped()
    {
        // Act
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson", rank: 1, total: 500m), Lifter(2, "Ari Arason")], hasTypedPlaces: true);

        // Assert
        IElement filled = PlaceField(cut);
        filled.GetAttribute("inputmode").ShouldBe("numeric");
        filled.GetAttribute("value").ShouldBe("1");
        filled.GetAttribute("aria-label").ShouldBe("Jón Jónsson, sæti");
        IElement empty = PlaceField(cut, participationId: 2);
        empty.GetAttribute("value").ShouldBe(string.Empty);
        empty.ClassList.ShouldContain("is-empty");
        cut.FindAll(".medal-badge").ShouldBeEmpty();
    }

    [Fact]
    public void ShowsNoPlaceField_WhenPlacesAreAutomatic()
    {
        // Act
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson", rank: 1, total: 500m), Lifter(2, "Ari Arason", rank: 2, disqualified: true)]);

        // Assert
        cut.FindAll("input.place-input").ShouldBeEmpty();
        cut.FindAll(".place-label").ShouldBeEmpty();
        cut.FindAll(".entry-row").Select(r => r.QuerySelector(".entry-place")!.TextContent.Trim()).ShouldBe(["–", "1"]);
        cut.FindAll(".medal-badge").Count.ShouldBe(1);
    }

    [Fact]
    public void ShowsTheStoredPlace_WhenTheLifterIsDisqualifiedButNotOut()
    {
        // Act
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson", rank: 7, disqualified: true)], hasTypedPlaces: true);

        // Assert
        PlaceField(cut).GetAttribute("value").ShouldBe("7");
    }

    [Theory]
    [InlineData(0, "")]
    [InlineData(-1, "")]
    [InlineData(int.MaxValue - 1, "")]
    [InlineData(int.MaxValue, "")]
    [InlineData(99, "99")]
    [InlineData(150, "150")]
    public void ShowsAStoredPlaceWithoutAMessage_OrAnEmptyFieldWhenItIsNoPlace(int stored, string shown)
    {
        // Act
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson", rank: stored)], hasTypedPlaces: true);

        // Assert
        PlaceField(cut).GetAttribute("value").ShouldBe(shown);
        cut.FindAll(".place-message").ShouldBeEmpty();
    }

    [Fact]
    public void ShowsADashAndNoField_WhenTheLifterIsOutAtAMeetWithTypedPlaces()
    {
        // Act
        IRenderedComponent<EntryTable> cut = Render(
            [Lifter(1, "Jón Jónsson", rank: 4, attempts: FailedSquats(3)), Lifter(2, "Þór Þórsson", rank: 5) with { BannedOnMeetDate = true }],
            hasTypedPlaces: true);

        // Assert
        cut.FindAll("input.place-input").ShouldBeEmpty();
        cut.FindAll(".entry-place").Select(c => c.LastChild!.TextContent.Trim()).ShouldBe(["–", "–"]);
    }

    [Fact]
    public async Task ShowsTheStoredPlaceAgain_WhenAnAttemptOfALifterWhoIsOutIsCorrected()
    {
        // Arrange
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson", rank: 4, attempts: FailedSquats(3))], hasTypedPlaces: true);

        // Act
        await CommitAsync(cut, Discipline.Squat, 3, "200", good: true);

        // Assert
        PlaceField(cut).GetAttribute("value").ShouldBe("4");
    }

    [Theory]
    [InlineData("1", 1)]
    [InlineData("99", 99)]
    [InlineData(" 07 ", 7)]
    public async Task SavesThePlace_WhenItIsAWholeNumberFrom1To99(string typed, int saved)
    {
        // Arrange
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson")], hasTypedPlaces: true);

        // Act
        await CommitPlaceAsync(cut, typed);

        // Assert
        _http.Writes.ShouldBe([$"PUT /meets/1/participants/1/place {saved}"]);
        PlaceField(cut).GetAttribute("value").ShouldBe(saved.ToString(System.Globalization.CultureInfo.InvariantCulture));
        _savedLifters.ShouldHaveSingleItem().Rank.ShouldBe(saved);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public async Task RemovesThePlace_WhenAFilledPlaceIsEmptied(string typed)
    {
        // Arrange
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson", rank: 7)], hasTypedPlaces: true);

        // Act
        await CommitPlaceAsync(cut, typed);

        // Assert
        _http.Writes.ShouldBe(["DELETE /meets/1/participants/1/place"]);
        PlaceField(cut).ClassList.ShouldContain("is-empty");
        _savedLifters.ShouldHaveSingleItem().Rank.ShouldBe(0);
    }

    [Theory]
    [InlineData("82,5")]
    [InlineData("0")]
    [InlineData("100")]
    [InlineData("-5")]
    [InlineData("+5")]
    [InlineData("1a")]
    [InlineData("99999999999999999999")]
    public async Task ShowsInvalidPlaceMessageAndSendsNothing_WhenTheValueIsNoPlace(string typed)
    {
        // Arrange
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson", rank: 7)], hasTypedPlaces: true);

        // Act
        await CommitPlaceAsync(cut, typed);

        // Assert
        _http.Writes.ShouldBeEmpty();
        IElement field = PlaceField(cut);
        field.GetAttribute("value").ShouldBe(typed);
        field.GetAttribute("aria-invalid").ShouldBe("true");
        field.ClassList.ShouldContain("is-invalid");
        cut.Find($"#{field.GetAttribute("aria-describedby")}").TextContent.ShouldBe("Ekki gilt sæti");
    }

    [Theory]
    [InlineData(7, "07")]
    [InlineData(150, "150")]
    public async Task SendsNothing_WhenTheNumberEqualsTheStoredPlace(int stored, string typed)
    {
        // Arrange
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson", rank: stored)], hasTypedPlaces: true);

        // Act
        await CommitPlaceAsync(cut, typed);

        // Assert
        _http.Writes.ShouldBeEmpty();
        cut.FindAll(".place-message").ShouldBeEmpty();
    }

    [Fact]
    public async Task SendsThePlaceAfterTheAttemptBeforeIt_WhileTheAttemptWaitsForItsRetry()
    {
        // Arrange
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson")], hasTypedPlaces: true);
        _http.FailNextWrites = 1;
        _ = CommitAsync(cut, Discipline.Squat, 1, "200", good: true);
        await WaitForRetryTimerAsync();

        // Act
        await CommitPlaceAsync(cut, "7");
        List<string> whileRetryWaits = [.. _http.Writes];
        _time.Advance(TimeSpan.FromSeconds(5));

        // Assert
        whileRetryWaits.ShouldBe(["PUT /meets/1/participants/1/attempts/1/1 200 True"]);
        await Eventually.AssertAsync(() => _http.Writes.ShouldBe(
        [
            "PUT /meets/1/participants/1/attempts/1/1 200 True",
            "PUT /meets/1/participants/1/attempts/1/1 200 True",
            "PUT /meets/1/participants/1/place 7",
        ]));
    }

    [Fact]
    public async Task MarksThePlaceUnsavedAndRetriesIt_WhenItsSaveFails()
    {
        // Arrange
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson")], hasTypedPlaces: true);
        _http.FailNextWrites = 1;
        _ = CommitPlaceAsync(cut, "7");
        await WaitForRetryTimerAsync();
        await cut.WaitForAssertionAsync(() => PlaceField(cut).GetAttribute("data-unsaved").ShouldBe("Ekki vistað enn"));
        PlaceField(cut).ClassList.ShouldContain("is-unsaved");

        // Act
        _time.Advance(TimeSpan.FromSeconds(5));

        // Assert
        await cut.WaitForAssertionAsync(() => PlaceField(cut).ClassList.ShouldNotContain("is-unsaved"));
        _http.Writes.ShouldBe(["PUT /meets/1/participants/1/place 7", "PUT /meets/1/participants/1/place 7"]);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.Conflict)]
    public async Task ShowsGeneralMessageUnderThePlaceAndDoesNotRetry_WhenTheServerRefusesIt(HttpStatusCode status)
    {
        // Arrange
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson")], hasTypedPlaces: true);
        _http.WriteStatus = status;

        // Act
        await CommitPlaceAsync(cut, "7");

        // Assert
        IElement field = PlaceField(cut);
        cut.Find($"#{field.GetAttribute("aria-describedby")}").TextContent.ShouldBe("Villa kom upp. Reyndu aftur síðar.");
        field.ClassList.ShouldContain("is-unsaved");
        _http.Writes.Count.ShouldBe(1);
        _time.ActiveTimerCount.ShouldBe(0);
    }

    [Fact]
    public async Task ShowsNoMessageUnderThePlace_WhenTheSessionHasExpired()
    {
        // Arrange
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson")], hasTypedPlaces: true);
        _http.WriteStatus = HttpStatusCode.Unauthorized;

        // Act
        await CommitPlaceAsync(cut, "7");

        // Assert
        cut.FindAll(".place-message").ShouldBeEmpty();
        PlaceField(cut).ClassList.ShouldContain("is-unsaved");
        _time.ActiveTimerCount.ShouldBe(0);
    }

    [Fact]
    public async Task KeepsTheUnsavedPlace_WhenTheLifterIsReloadedAfterAnAttemptIsSaved()
    {
        // Arrange
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson", rank: 7)], hasTypedPlaces: true);
        await CommitPlaceAsync(cut, "82,5");
        _http.Refreshed = Lifter(1, "Jón Jónsson", rank: 7, attempts: SavedSquats(200m));

        // Act
        await CommitAsync(cut, Discipline.Squat, 1, "200", good: true);
        cut.Render(p => p.Add(c => c.Participations, [_savedLifters.ShouldHaveSingleItem()]));

        // Assert
        PlaceField(cut).GetAttribute("value").ShouldBe("82,5");
    }

    [Fact]
    public async Task ShowsTheReloadedPlace_WhenThePlaceHasNoChangeToSave()
    {
        // Arrange
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson", rank: 7)], hasTypedPlaces: true);

        // Act
        cut.Render(p => p.Add(c => c.Participations, [Lifter(1, "Jón Jónsson", rank: 8)]));

        // Assert
        PlaceField(cut).GetAttribute("value").ShouldBe("8");
        await CommitPlaceAsync(cut, "8");
        _http.Writes.ShouldBeEmpty();
    }

    [Fact]
    public async Task SendsTheOldPlaceAgain_WhenItIsTypedBackWhileAnotherPlaceIsOnItsWay()
    {
        // Arrange
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson", rank: 7)], hasTypedPlaces: true);
        TaskCompletionSource answer = HoldNextWrite();
        Task first = CommitPlaceAsync(cut, "8");
        await CommitPlaceAsync(cut, "7");

        // Act
        answer.SetResult();
        await first;

        // Assert
        await Eventually.AssertAsync(() => _http.Writes.ShouldBe(
        [
            "PUT /meets/1/participants/1/place 8",
            "PUT /meets/1/participants/1/place 7",
        ]));
    }

    [Fact]
    public async Task StillSendsAValidPlace_WhenTheLifterGoesOutBeforeItIsSaved()
    {
        // Arrange
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson", attempts: FailedSquats(2))], hasTypedPlaces: true);
        TaskCompletionSource answer = HoldNextWrite();
        Task attempt = CommitAsync(cut, Discipline.Squat, 3, "200", good: false);
        await CommitPlaceAsync(cut, "7");

        // Act
        answer.SetResult();
        await attempt;

        // Assert
        await Eventually.AssertAsync(() => _http.Writes[^1].ShouldBe("PUT /meets/1/participants/1/place 7"));
        cut.FindAll("input.place-input").ShouldBeEmpty();
        await Eventually.AssertAsync(() => _savedLifters[^1].Rank.ShouldBe(7));
    }

    [Theory]
    [InlineData("abc", HttpStatusCode.NoContent)]
    [InlineData("8", HttpStatusCode.Conflict)]
    public async Task GoesBackToTheStoredPlace_WhenTheLifterGoesOutWithAPlaceThatCannotBeSaved(string typed, HttpStatusCode placeStatus)
    {
        // Arrange
        IRenderedComponent<EntryTable> cut = Render([Lifter(1, "Jón Jónsson", rank: 4, attempts: FailedSquats(2))], hasTypedPlaces: true);
        _http.WriteStatus = placeStatus;
        await CommitPlaceAsync(cut, typed);
        _http.WriteStatus = HttpStatusCode.NoContent;
        await CommitAsync(cut, Discipline.Squat, 3, "200", good: false);
        cut.FindAll("input.place-input").ShouldBeEmpty();

        // Act
        await CommitAsync(cut, Discipline.Squat, 3, "200", good: true);

        // Assert
        PlaceField(cut).GetAttribute("value").ShouldBe("4");
        cut.FindAll(".place-message").ShouldBeEmpty();
    }

    [Fact]
    public async Task LogsTheLostPlace_WhenTheTableIsRemovedBeforeTheServerRefusesIt()
    {
        // Arrange
        IRenderedComponent<EntryTable> cut = Render([Lifter(5, "Jón Jónsson")], hasTypedPlaces: true);
        TaskCompletionSource answer = HoldNextWrite();
        _http.WriteStatus = HttpStatusCode.Conflict;
        Task commit = CommitPlaceAsync(cut, "7", participationId: 5);
        Task disposal = _context.DisposeComponentsAsync();

        // Act
        answer.SetResult();
        await commit;
        await disposal;

        // Assert
        (LogLevel level, Dictionary<string, object?> values) = _logger.Entries.ShouldHaveSingleItem();
        level.ShouldBe(LogLevel.Warning);
        values["ParticipationId"].ShouldBe(5);
        values["Failure"].ShouldBe("409");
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

    private static IElement PlaceField(IRenderedComponent<EntryTable> cut, int participationId = 1) =>
        cut.Find($"#place-{participationId}");

    private static Task CommitPlaceAsync(IRenderedComponent<EntryTable> cut, string value, int participationId = 1) =>
        cut.InvokeAsync(() => PlaceField(cut, participationId)
            .TriggerEventAsync("onattemptcommit", new AttemptCommitEventArgs { Value = value }));

    private static IEnumerable<MeetAttempt> FailedSquats(int rounds) =>
        Enumerable.Range(1, rounds).Select(r => new MeetAttempt(Discipline.Squat, (short)r, 200m, false));

    private static IEnumerable<MeetAttempt> SavedSquats(params decimal[] weights) =>
        weights.Select((w, i) => new MeetAttempt(Discipline.Squat, (short)(i + 1), w, true));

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
            Attempts: attempts ?? [])
        {
            WeightCategoryMaxWeight = 83m,
        };

    private TaskCompletionSource HoldNextWrite()
    {
        TaskCompletionSource answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _http.HoldNextWrite = answer.Task;
        return answer;
    }

    private void ShouldHaveLoggedOnce(int participationId, Discipline discipline, short round, string failure)
    {
        (LogLevel level, Dictionary<string, object?> values) = _logger.Entries.ShouldHaveSingleItem();
        level.ShouldBe(LogLevel.Warning);
        values["ParticipationId"].ShouldBe(participationId);
        values["Discipline"].ShouldBe(discipline);
        values["Round"].ShouldBe(round);
        values["Failure"].ShouldBe(failure);
    }

    private Task WaitForRetryTimerAsync() =>
        Eventually.AssertAsync(() => _time.ActiveTimerCount.ShouldBe(1));

    private IRenderedComponent<EntryTable> Render(
        List<MeetParticipation> lifters,
        bool isInternational = false,
        IReadOnlyList<Discipline>? disciplines = null,
        bool hasTypedPlaces = false) =>
        _context.Render<EntryTable>(p => p
            .Add(c => c.Participations, lifters)
            .Add(c => c.Disciplines, disciplines ?? Powerlifting)
            .Add(c => c.IsInternational, isInternational)
            .Add(c => c.HasTypedPlaces, hasTypedPlaces)
            .Add(c => c.OnParticipantChanged, () => _changes++)
            .Add(c => c.OnAttemptSaved, _savedLifters.Add));

    private sealed class FakeHttpHandler : HttpMessageHandler
    {
        public List<string> Writes { get; } = [];

        public HttpStatusCode WriteStatus { get; set; } = HttpStatusCode.NoContent;

        public bool ThrowOnWrite { get; set; }

        public int FailNextWrites { get; set; }

        public int TimeOutNextWrites { get; set; }

        public ErrorResponse? WriteError { get; set; }

        public Task? HoldNextWrite { get; set; }

        public Exception? WriteException { get; set; }

        public Task? HoldNextRead { get; set; }

        public Exception? ReadException { get; set; }

        public int Reads { get; private set; }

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
                Reads++;

                if (HoldNextRead is { } holdRead)
                {
                    HoldNextRead = null;
                    await holdRead.WaitAsync(cancellationToken);
                }

                if (ReadException is not null)
                {
                    throw ReadException;
                }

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
            else if (request.Content is not null && path.EndsWith("/place", StringComparison.Ordinal))
            {
                SetPlaceCommand? command = await request.Content.ReadFromJsonAsync<SetPlaceCommand>(cancellationToken);
                body = $" {command!.Place}";
            }

            Writes.Add($"{request.Method} {path}{body}");

            if (HoldNextWrite is { } hold)
            {
                HoldNextWrite = null;
                await hold.WaitAsync(cancellationToken);
            }

            if (WriteException is not null)
            {
                throw WriteException;
            }

            if (ThrowOnWrite)
            {
                throw new HttpRequestException("Connection refused");
            }

            if (TimeOutNextWrites > 0)
            {
                TimeOutNextWrites--;
                throw new TaskCanceledException("The request timed out.");
            }

            if (FailNextWrites > 0)
            {
                FailNextWrites--;
                return new HttpResponseMessage(HttpStatusCode.InternalServerError);
            }

            return WriteError is null
                ? new HttpResponseMessage(WriteStatus)
                : new HttpResponseMessage(WriteStatus) { Content = JsonContent.Create(WriteError) };
        }
    }

    private sealed class CapturingLogger : ILogger<EntryRow>
    {
        public List<(LogLevel Level, Dictionary<string, object?> Values)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter) =>
            Entries.Add((logLevel, new Dictionary<string, object?>((IEnumerable<KeyValuePair<string, object?>>)state!)));
    }
}
