using System.Net;

using Bunit;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Web.Client.Features.Athletes.Components.ClubHistory;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Athletes.ClubHistory;

public sealed class AdminClubHistoryTests : IDisposable
{
    private const string AddDialog = "#add-club-history-dialog";
    private const string CorrectDialog = "#correct-club-history-dialog";
    private const string ClubAdminReason = "Sigríður Jónsdóttir er stjórnandi félagsins Stjarnan. Taka þarf það hlutverk af áður en skipt er um félag.";

    private static readonly AthleteClubHistoryEntryDetails Stjarnan = new(
        3, 3, "Stjarnan", "stjarnan", "STJ", null, new DateOnly(2024, 10, 22), IsEstimated: false, HasBoardExemption: true, StartYear: 2024, EndYear: null);

    private static readonly AthleteClubHistoryEntryDetails Massi = new(
        2, 2, "Massi", "massi", "MAS", null, new DateOnly(2024, 2, 11), IsEstimated: false, HasBoardExemption: false, StartYear: 2024, EndYear: 2024);

    private static readonly AthleteClubHistoryEntryDetails Armann = new(
        1, 1, "Ármann", "armann", "ÁRM", null, new DateOnly(2019, 2, 14), IsEstimated: true, HasBoardExemption: false, StartYear: 2019, EndYear: 2024);

    private readonly BunitContext _context = new();
    private ClubHistoryMockHandler? _handler;

    [Fact]
    public void ShowsExactStartDateAndMarksUnderEachClub()
    {
        // Act
        IRenderedComponent<AdminClubHistory> cut = Render([Stjarnan, Massi, Armann]);

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".club-history-detail").Select(d => d.TextContent).ShouldBe(
        [
            "Frá 22.10.2024 · Undanþága stjórnar",
            "Frá 11.02.2024",
            "Frá 14.02.2019 (áætlað)",
        ]));
    }

    [Fact]
    public void MarksEntryTheClubEntered_WithWhoWhenAndBothDates()
    {
        // Arrange
        AthleteClubHistoryEntryDetails marked = Stjarnan with
        {
            HasBoardExemption = false,
            ClubEntered = new ClubEnteredStartDate("felag", new DateTime(2027, 1, 10, 12, 0, 0, DateTimeKind.Utc), new DateOnly(2024, 10, 22), new DateOnly(2024, 12, 1)),
        };

        // Act
        IRenderedComponent<AdminClubHistory> cut = Render([marked, Massi]);

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".club-entered-mark").Count.ShouldBe(1));
        cut.Find(".club-entered-mark").TextContent.ShouldBe("Skráð af félagi");
        cut.Find(".club-entered-dates").TextContent.Trim().ShouldBe("í félaginu frá 22.10.2024, var 01.12.2024");
        cut.Find(".club-entered-who").TextContent.Trim().ShouldBe("· felag, 10.01.2027");
    }

    [Fact]
    public void ShowsBreytaOnEachEntryAndSkraFelagaskiptiInTheHeading()
    {
        // Act
        IRenderedComponent<AdminClubHistory> cut = Render([Stjarnan, Massi, Armann]);

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".club-history-edit").Select(b => b.TextContent.Trim()).ShouldBe(["Breyta", "Breyta", "Breyta"]));
        cut.Find(".club-history-head #add-club-history-entry").TextContent.ShouldBe("Skrá félagaskipti");
    }

    [Fact]
    public void ShowsHeadingAndSkraFelagaskipti_WhenHistoryIsEmpty()
    {
        // Act
        IRenderedComponent<AdminClubHistory> cut = Render([]);

        // Assert
        cut.WaitForAssertion(() => cut.Find("h2#felog").TextContent.ShouldBe("Félög"));
        cut.Find("#add-club-history-entry").ShouldNotBeNull();
        cut.FindAll(".club-history-table").ShouldBeEmpty();
    }

    [Fact]
    public void AddDialog_NamesAthleteAndCurrentClub()
    {
        // Act
        IRenderedComponent<AdminClubHistory> cut = OpenAddDialog([Stjarnan, Massi, Armann]);

        // Assert
        cut.Find($"{AddDialog} .edit-dialog-context").TextContent.ShouldBe("Sigríður Jónsdóttir, nú í Stjarnan");
    }

    [Fact]
    public void AddDialog_NamesOnlyAthlete_WhenAthleteHasNoClub()
    {
        // Act
        IRenderedComponent<AdminClubHistory> cut = OpenAddDialog([]);

        // Assert
        cut.Find($"{AddDialog} .edit-dialog-context").TextContent.ShouldBe("Sigríður Jónsdóttir");
    }

    [Fact]
    public void AddDialog_AsksForBoardExemptionAndKeepsVistaOff_WhenYearAlreadyHasASwitch()
    {
        // Arrange
        IRenderedComponent<AdminClubHistory> cut = OpenAddDialog([Stjarnan, Massi, Armann]);
        cut.Find($"{AddDialog}-club").Change("4");

        // Act
        cut.Find($"{AddDialog}-date").Change("2024-12-10");

        // Assert
        cut.Find($"{AddDialog} .club-history-exemption").TextContent.ShouldContain(
            "Skipti síðast um félag 22.10.2024. Aðeins má skipta einu sinni á ári nema stjórn KRAFT veiti undanþágu.");
        cut.Find($"{AddDialog} .club-history-exemption-check").TextContent.Trim().ShouldBe("Undanþága stjórnar");
        cut.Find($"{AddDialog} button[type='submit']").HasAttribute("disabled").ShouldBeTrue();
    }

    [Fact]
    public void AddDialog_SendsBoardExemption_WhenTicked()
    {
        // Arrange
        IRenderedComponent<AdminClubHistory> cut = OpenAddDialog([Stjarnan, Massi, Armann]);
        cut.Find($"{AddDialog}-club").Change("4");
        cut.Find($"{AddDialog}-date").Change("2024-12-10");

        // Act
        cut.Find($"{AddDialog}-exemption").Change(true);
        cut.Find($"{AddDialog} form").Submit();

        // Assert
        Eventually.Assert(() => _handler!.Requests.ShouldContain(r =>
            r.Method == HttpMethod.Post
            && r.Path == "/athletes/test-athlete/clubhistory"
            && r.Body!.Contains("\"clubId\":4", StringComparison.Ordinal)
            && r.Body.Contains("\"startDate\":\"2024-12-10\"", StringComparison.Ordinal)
            && r.Body.Contains("\"hasBoardExemption\":true", StringComparison.Ordinal)));
    }

    [Fact]
    public void AddDialog_SavesWithoutExemption_WhenYearHasNoOtherSwitch()
    {
        // Arrange
        IRenderedComponent<AdminClubHistory> cut = OpenAddDialog([Stjarnan, Massi, Armann]);
        cut.Find($"{AddDialog}-club").Change("4");
        cut.Find($"{AddDialog}-date").Change("2026-10-01");

        // Act
        cut.Find($"{AddDialog} form").Submit();

        // Assert
        cut.FindAll($"{AddDialog} .club-history-exemption").ShouldBeEmpty();
        Eventually.Assert(() => _handler!.Requests.ShouldContain(r =>
            r.Method == HttpMethod.Post && r.Body!.Contains("\"hasBoardExemption\":false", StringComparison.Ordinal)));
    }

    [Fact]
    public void AddDialog_AsksNoExemption_WhenNewEntryBecomesTheOldest()
    {
        // Arrange
        IRenderedComponent<AdminClubHistory> cut = OpenAddDialog([Stjarnan, Massi, Armann]);

        // Act
        cut.Find($"{AddDialog}-date").Change("2019-01-01");

        // Assert
        cut.FindAll($"{AddDialog} .club-history-exemption").ShouldBeEmpty();
    }

    [Fact]
    public void AddDialog_RevealsBoardExemption_WhenApiAnswersOneSwitchPerYear()
    {
        // Arrange
        IRenderedComponent<AdminClubHistory> cut = OpenAddDialog([Stjarnan, Massi, Armann]);
        _handler!.RespondToNextWrite(HttpStatusCode.Conflict, ErrorCodes.ClubHistoryOneSwitchPerYear);
        cut.Find($"{AddDialog}-club").Change("4");
        cut.Find($"{AddDialog}-date").Change("2026-10-01");

        // Act
        cut.Find($"{AddDialog} form").Submit();

        // Assert
        cut.WaitForAssertion(() => cut.Find($"{AddDialog}-exemption").ShouldNotBeNull());
        cut.Find($"{AddDialog} button[type='submit']").HasAttribute("disabled").ShouldBeTrue();
    }

    [Fact]
    public void AddDialog_ShowsMessage_WhenAnotherEntryStartsTheSameDay()
    {
        // Arrange
        IRenderedComponent<AdminClubHistory> cut = OpenAddDialog([Stjarnan, Massi, Armann]);
        _handler!.RespondToNextWrite(HttpStatusCode.Conflict, ErrorCodes.ClubHistoryDuplicateStartDate);
        cut.Find($"{AddDialog}-club").Change("4");
        cut.Find($"{AddDialog}-date").Change("2026-10-01");

        // Act
        cut.Find($"{AddDialog} form").Submit();

        // Assert
        cut.WaitForAssertion(() => cut.Find($"{AddDialog} .edit-dialog-error").TextContent.ShouldBe("Önnur færsla byrjar sama dag."));
    }

    [Fact]
    public void AddDialog_ReloadsHistory_AfterSave()
    {
        // Arrange
        IRenderedComponent<AdminClubHistory> cut = OpenAddDialog([Stjarnan, Massi, Armann]);
        cut.Find($"{AddDialog}-club").Change("4");
        cut.Find($"{AddDialog}-date").Change("2026-10-01");

        // Act
        cut.Find($"{AddDialog} form").Submit();

        // Assert
        Eventually.Assert(() => _handler!.EntriesRequestCount.ShouldBe(2));
    }

    [Fact]
    public void AddDialog_ShowsHowManyResultsGetTheNewClub()
    {
        // Arrange
        IRenderedComponent<AdminClubHistory> cut = OpenAddDialog([Stjarnan, Massi, Armann]);
        _handler!.ChangedResultCount = 1;

        // Act
        cut.Find($"{AddDialog}-club").Change("4");
        cut.Find($"{AddDialog}-date").Change("2026-10-01");

        // Assert
        cut.WaitForAssertion(() => cut.Find($"{AddDialog} .club-history-preview").TextContent.ShouldBe("1 úrslit frá þessum degi fá félagið Breiðablik."));
    }

    [Fact]
    public void AddDialog_SaysNoResultsChange_WhenNoResultGetsAnotherClub()
    {
        // Arrange
        IRenderedComponent<AdminClubHistory> cut = OpenAddDialog([Stjarnan, Massi, Armann]);

        // Act
        cut.Find($"{AddDialog}-club").Change("4");

        // Assert
        cut.WaitForAssertion(() => cut.Find($"{AddDialog} .club-history-preview").TextContent.ShouldBe("Engin úrslit breytast."));
    }

    [Fact]
    public void AddDialog_AsksTheServerToCountWithChosenClubAndDate()
    {
        // Arrange
        IRenderedComponent<AdminClubHistory> cut = OpenAddDialog([Stjarnan, Massi, Armann]);

        // Act
        cut.Find($"{AddDialog}-club").Change("4");
        cut.Find($"{AddDialog}-date").Change("2026-10-01");

        // Assert
        Eventually.Assert(() => _handler!.Requests.ShouldContain(r =>
            r.Method == HttpMethod.Get
            && r.Path == "/athletes/test-athlete/clubhistory/preview?clubId=4&startDate=2026-10-01&hasBoardExemption=false"));
    }

    [Fact]
    public void AddDialog_ShowsMessageAndKeepsSaveOff_WhenAResultWouldLoseItsClub()
    {
        // Arrange
        IRenderedComponent<AdminClubHistory> cut = OpenAddDialog([Stjarnan, Massi, Armann]);
        _handler!.RespondToNextPreview(HttpStatusCode.Conflict, ErrorCodes.ClubHistoryResultWouldLoseClub);

        // Act
        cut.Find($"{AddDialog}-club").Change("4");

        // Assert
        cut.WaitForAssertion(() => cut.Find($"{AddDialog} .edit-dialog-error").TextContent
            .ShouldBe("Úrslit sem hafa félag yrðu án félags. Breyttu dagsetningunni eða fjarlægðu ekki elstu færsluna."));
        cut.Find($"{AddDialog} button[type='submit']").HasAttribute("disabled").ShouldBeTrue();
    }

    [Fact]
    public void AddDialog_ShowsReasonAndKeepsSaveOff_WhenTheLifterIsAClubAdmin()
    {
        // Arrange
        IRenderedComponent<AdminClubHistory> cut = OpenAddDialog([Stjarnan, Massi, Armann]);
        _handler!.RespondToNextPreview(HttpStatusCode.Conflict, ErrorCodes.ClubHistoryAthleteIsClubAdmin, ClubAdminReason);

        // Act
        cut.Find($"{AddDialog}-club").Change("4");

        // Assert
        cut.WaitForAssertion(() => cut.Find($"{AddDialog} .edit-dialog-error").TextContent.ShouldBe(ClubAdminReason));
        cut.Find($"{AddDialog} button[type='submit']").HasAttribute("disabled").ShouldBeTrue();
    }

    [Fact]
    public void CorrectDialog_ShowsReason_WhenRemovingAClubAdminsCurrentEntry()
    {
        // Arrange
        IRenderedComponent<AdminClubHistory> cut = OpenCorrectDialog([Stjarnan, Massi, Armann], rowIndex: 0);
        _handler!.RespondToNextPreview(HttpStatusCode.Conflict, ErrorCodes.ClubHistoryAthleteIsClubAdmin, ClubAdminReason);

        // Act
        cut.Find($"{CorrectDialog} .edit-dialog-remove").Click();

        // Assert
        cut.WaitForAssertion(() => cut.Find($"{CorrectDialog} .edit-dialog-error").TextContent.ShouldBe(ClubAdminReason));
    }

    [Fact]
    public void CorrectDialog_ShowsHowManyResultsGetAnotherClub()
    {
        // Arrange
        IRenderedComponent<AdminClubHistory> cut = OpenCorrectDialog([Stjarnan, Massi, Armann], rowIndex: 1);
        _handler!.ChangedResultCount = 2;

        // Act
        cut.Find($"{CorrectDialog}-date").Change("2024-03-01");

        // Assert
        cut.WaitForAssertion(() => cut.Find($"{CorrectDialog} .club-history-preview").TextContent.ShouldBe("2 úrslit fá annað félag."));
        _handler.Requests.ShouldContain(r =>
            r.Method == HttpMethod.Get
            && r.Path == "/athletes/test-athlete/clubhistory/2/preview?clubId=2&startDate=2024-03-01");
    }

    [Fact]
    public void CorrectDialog_ShowsHowManyResultsGetAnotherClub_OnFirstRemoveClick()
    {
        // Arrange
        IRenderedComponent<AdminClubHistory> cut = OpenCorrectDialog([Stjarnan, Massi, Armann], rowIndex: 1);
        _handler!.ChangedResultCount = 3;

        // Act
        cut.Find($"{CorrectDialog} .edit-dialog-remove").Click();

        // Assert
        cut.WaitForAssertion(() => cut.Find($"{CorrectDialog} .club-history-removal-preview").TextContent.ShouldBe("3 úrslit fá annað félag."));
        _handler.Requests.ShouldContain(r => r.Method == HttpMethod.Get && r.Path == "/athletes/test-athlete/clubhistory/2/removal-preview");
    }

    [Fact]
    public void CorrectDialog_ShowsMessageAndKeepsEntry_WhenRemovalWouldLeaveAResultWithoutClub()
    {
        // Arrange
        IRenderedComponent<AdminClubHistory> cut = OpenCorrectDialog([Stjarnan, Massi, Armann], rowIndex: 2);
        _handler!.RespondToNextPreview(HttpStatusCode.Conflict, ErrorCodes.ClubHistoryResultWouldLoseClub);

        // Act
        cut.Find($"{CorrectDialog} .edit-dialog-remove").Click();

        // Assert
        cut.WaitForAssertion(() => cut.Find($"{CorrectDialog} .edit-dialog-error").TextContent
            .ShouldBe("Úrslit sem hafa félag yrðu án félags. Breyttu dagsetningunni eða fjarlægðu ekki elstu færsluna."));
        cut.Find($"{CorrectDialog} .edit-dialog-remove").TextContent.Trim().ShouldBe("Fjarlægja úr félagasögu");
    }

    [Fact]
    public void CorrectDialog_StartsAtTheEntrysClubAndDate()
    {
        // Act
        IRenderedComponent<AdminClubHistory> cut = OpenCorrectDialog([Stjarnan, Massi, Armann], rowIndex: 0);

        // Assert
        cut.Find($"{CorrectDialog} .edit-dialog-title").TextContent.ShouldBe("Breyta félagi");
        cut.Find($"{CorrectDialog} .edit-dialog-context").TextContent.ShouldBe("Sigríður Jónsdóttir");
        cut.Find($"{CorrectDialog}-club option[selected]").TextContent.ShouldBe("Stjarnan");
        cut.Find($"{CorrectDialog}-date").GetAttribute("value").ShouldBe("2024-10-22");
    }

    [Fact]
    public void CorrectDialog_SendsClubAndDateToTheEntry()
    {
        // Arrange
        IRenderedComponent<AdminClubHistory> cut = OpenCorrectDialog([Stjarnan, Massi, Armann], rowIndex: 1);
        cut.Find($"{CorrectDialog}-club").Change("4");
        cut.Find($"{CorrectDialog}-date").Change("2024-03-01");

        // Act
        cut.Find($"{CorrectDialog} form").Submit();

        // Assert
        Eventually.Assert(() => _handler!.Requests.ShouldContain(r =>
            r.Method == HttpMethod.Put
            && r.Path == "/athletes/test-athlete/clubhistory/2"
            && r.Body!.Contains("\"clubId\":4", StringComparison.Ordinal)
            && r.Body.Contains("\"startDate\":\"2024-03-01\"", StringComparison.Ordinal)));
    }

    [Fact]
    public void CorrectDialog_ShowsMessage_WhenNeighbourHasTheSameClub()
    {
        // Arrange
        IRenderedComponent<AdminClubHistory> cut = OpenCorrectDialog([Stjarnan, Massi, Armann], rowIndex: 1);
        _handler!.RespondToNextWrite(HttpStatusCode.Conflict, ErrorCodes.ClubHistorySameClubInARow);
        cut.Find($"{CorrectDialog}-club").Change("3");

        // Act
        cut.Find($"{CorrectDialog} form").Submit();

        // Assert
        cut.WaitForAssertion(() => cut.Find($"{CorrectDialog} .edit-dialog-error").TextContent.ShouldBe("Færslan á undan eða eftir er með sama félag."));
    }

    [Fact]
    public void CorrectDialog_RemovesEntry_AfterConfirming()
    {
        // Arrange
        IRenderedComponent<AdminClubHistory> cut = OpenCorrectDialog([Stjarnan, Massi, Armann], rowIndex: 1);
        cut.Find($"{CorrectDialog} .edit-dialog-remove").TextContent.Trim().ShouldBe("Fjarlægja úr félagasögu");
        cut.Find($"{CorrectDialog} .edit-dialog-remove").Click();
        _handler!.Requests.ShouldNotContain(r => r.Method == HttpMethod.Delete);

        // Act
        cut.Find($"{CorrectDialog} .edit-dialog-remove").Click();

        // Assert
        Eventually.Assert(() => _handler.Requests.ShouldContain(r =>
            r.Method == HttpMethod.Delete && r.Path == "/athletes/test-athlete/clubhistory/2"));
    }

    [Fact]
    public void CorrectDialog_OffersNoRemoval_ForTheOnlyEntry()
    {
        // Act
        IRenderedComponent<AdminClubHistory> cut = OpenCorrectDialog([Armann], rowIndex: 0);

        // Assert
        cut.FindAll($"{CorrectDialog} .edit-dialog-remove").ShouldBeEmpty();
    }

    public void Dispose()
    {
        _handler?.Dispose();
        _context.Dispose();
    }

    private IRenderedComponent<AdminClubHistory> OpenAddDialog(List<AthleteClubHistoryEntryDetails> entries)
    {
        IRenderedComponent<AdminClubHistory> cut = Render(entries);
        Eventually.Assert(() => _handler!.Requests.Count.ShouldBe(2));
        cut.WaitForAssertion(() => cut.FindAll(".club-history-edit").Count.ShouldBe(entries.Count));
        cut.Find("#add-club-history-entry").Click();
        return cut;
    }

    private IRenderedComponent<AdminClubHistory> OpenCorrectDialog(List<AthleteClubHistoryEntryDetails> entries, int rowIndex)
    {
        IRenderedComponent<AdminClubHistory> cut = Render(entries);
        cut.WaitForAssertion(() => cut.FindAll(".club-history-edit").Count.ShouldBe(entries.Count));
        cut.FindAll(".club-history-edit")[rowIndex].Click();
        return cut;
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private IRenderedComponent<AdminClubHistory> Render(List<AthleteClubHistoryEntryDetails> entries)
    {
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        _handler = new ClubHistoryMockHandler(entries);
        _context.Services.AddSingleton(new HttpClient(_handler) { BaseAddress = new Uri("http://localhost") });
        _context.Services.AddSingleton<TimeProvider>(new ManualTimeProvider());
        _context.Services.AddSingleton<IConfiguration>(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ImageBaseUrl"] = "https://example.com/images" })
            .Build());

        return _context.Render<AdminClubHistory>(p => p
            .Add(c => c.Slug, "test-athlete")
            .Add(c => c.AthleteName, "Sigríður Jónsdóttir"));
    }
}
