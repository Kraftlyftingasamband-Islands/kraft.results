using System.Net;

using Bunit;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Web.Client.Features.Athletes.Components.Bans;

using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Athletes.Bans;

public sealed class AdminBansTests : IDisposable
{
    private const string Dialog = "#ban-dialog";
    private const string Submit = "#ban-dialog button[type='submit']";
    private const string Remove = "#ban-dialog .edit-dialog-remove";
    private const string Cancel = "#ban-dialog .edit-dialog-cancel";
    private const string ShowDialog = "Kraftresults.showDialog";
    private const string CloseDialog = "Kraftresults.closeDialog";

    private static readonly AthleteBan Later = new(2, new DateOnly(2026, 3, 1), new DateOnly(2027, 2, 28));
    private static readonly AthleteBan Earlier = new(1, new DateOnly(2019, 5, 4), new DateOnly(2020, 5, 3));

    private readonly BunitContext _context = new();
    private BansMockHandler? _handler;
    private int _changedCount;

    [Fact]
    public void ListsEachBanWithItsPeriodInTheOrderAnswered()
    {
        // Act
        IRenderedComponent<AdminBans> cut = Render([Later, Earlier]);

        // Assert
        cut.WaitForAssertion(() => cut.FindAll("tbody th").Select(c => c.TextContent.Trim()).ShouldBe(
        [
            "01.03.2026 – 28.02.2027",
            "04.05.2019 – 03.05.2020",
        ]));
    }

    [Fact]
    public void HasPeriodColumnAndVisuallyHiddenActionsColumn()
    {
        // Act
        IRenderedComponent<AdminBans> cut = Render([Later]);

        // Assert
        cut.WaitForAssertion(() => cut.FindAll("thead th").Select(c => c.TextContent.Trim()).ShouldBe(["Tímabil", "Aðgerðir"]));
        cut.Find("thead th .visually-hidden").TextContent.ShouldBe("Aðgerðir");
    }

    [Fact]
    public void ShowsBreytaNamingItsPeriodOnEachRow()
    {
        // Act
        IRenderedComponent<AdminBans> cut = Render([Later, Earlier]);

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".ban-edit").Select(b => (b.TextContent.Trim(), b.GetAttribute("aria-label"))).ShouldBe(
        [
            ("Breyta", "Breyta keppnisbanni 01.03.2026 – 28.02.2027"),
            ("Breyta", "Breyta keppnisbanni 04.05.2019 – 03.05.2020"),
        ]));
    }

    [Fact]
    public void SaysThereAreNoBans_WhenListIsEmpty()
    {
        // Act
        IRenderedComponent<AdminBans> cut = Render([]);

        // Assert
        cut.WaitForAssertion(() => cut.Find(".bans-empty").TextContent.ShouldBe("Engin keppnisbönn skráð."));
        cut.FindAll("table").ShouldBeEmpty();
    }

    [Fact]
    public void ShowsOnlyHeadingAndAddButton_WhileFirstLoadRuns()
    {
        // Arrange
        TaskCompletionSource gate = new();

        // Act
        IRenderedComponent<AdminBans> cut = Render([], listGate: gate);

        // Assert
        cut.Find("h2#keppnisbonn").TextContent.ShouldBe("Keppnisbönn");
        cut.Find("#add-ban").TextContent.ShouldBe("Skrá keppnisbann");
        cut.FindAll(".bans-empty, .bans-load-error, table").ShouldBeEmpty();
        gate.SetResult();
    }

    [Fact]
    public void ShowsAlertOnly_WhenListCannotBeLoaded()
    {
        // Act
        IRenderedComponent<AdminBans> cut = Render([], listStatus: HttpStatusCode.InternalServerError);

        // Assert
        cut.WaitForAssertion(() => cut.Find("[role='alert'].bans-load-error").TextContent.ShouldBe("Ekki tókst að sækja keppnisbönn."));
        cut.FindAll(".bans-empty, table").ShouldBeEmpty();
    }

    [Fact]
    public void ShowsAlert_WhenTheAnswerIsNotAList()
    {
        // Act
        IRenderedComponent<AdminBans> cut = Render([], listBody: "{}");

        // Assert
        cut.WaitForAssertion(() => cut.Find(".bans-load-error").TextContent.ShouldBe("Ekki tókst að sækja keppnisbönn."));
    }

    [Fact]
    public void KeepsEarlierRows_WhenReloadFails()
    {
        // Arrange
        IRenderedComponent<AdminBans> cut = OpenCorrectDialog([Later]);
        _handler!.RespondToNextList(HttpStatusCode.InternalServerError);

        // Act
        cut.Find($"{Dialog} form").Submit();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".bans-load-error").TextContent.ShouldBe("Ekki tókst að sækja keppnisbönn."));
        cut.FindAll("tbody tr").Count.ShouldBe(1);
    }

    [Fact]
    public void AddDialog_OpensWithEmptyDatesAndStatesTheEffect()
    {
        // Act
        IRenderedComponent<AdminBans> cut = OpenAddDialog([Later]);

        // Assert
        cut.Find($"{Dialog} .edit-dialog-title").TextContent.ShouldBe("Skrá keppnisbann");
        cut.Find($"{Dialog} .edit-dialog-context").TextContent.ShouldBe("Úrslit á mótum sem hefjast á tímabilinu verða „Úr leik“ og met eru reiknuð aftur.");
        cut.FindAll($"{Dialog} label").Select(l => l.TextContent).ShouldBe(["Frá", "Til"]);
        cut.FindAll($"{Dialog} input[type='date']").Select(i => i.GetAttribute("value")).ShouldBe([string.Empty, string.Empty]);
        cut.Find(Submit).TextContent.Trim().ShouldBe("Vista");
        cut.Find(Cancel).TextContent.Trim().ShouldBe("Hætta við");
        cut.FindAll(Remove).ShouldBeEmpty();
        _context.JSInterop.VerifyInvoke(ShowDialog).Arguments.ShouldBe(["ban-dialog"]);
    }

    [Fact]
    public void CorrectDialog_OpensWithTheBansDates()
    {
        // Act
        IRenderedComponent<AdminBans> cut = OpenCorrectDialog([Later]);

        // Assert
        cut.Find($"{Dialog} .edit-dialog-title").TextContent.ShouldBe("Breyta keppnisbanni");
        cut.Find($"{Dialog}-from").GetAttribute("value").ShouldBe("2026-03-01");
        cut.Find($"{Dialog}-to").GetAttribute("value").ShouldBe("2027-02-28");
    }

    [Fact]
    public void AsksForADateAtEachEmptyFieldAndSendsNothing()
    {
        // Arrange
        IRenderedComponent<AdminBans> cut = OpenAddDialog([]);

        // Act
        cut.Find($"{Dialog} form").Submit();

        // Assert
        foreach (string field in (string[])["from", "to"])
        {
            AngleSharp.Dom.IElement input = cut.Find($"{Dialog}-{field}");
            input.GetAttribute("aria-invalid").ShouldBe("true");
            cut.Find($"#{input.GetAttribute("aria-describedby")}").TextContent.ShouldBe("Veldu dagsetningu.");
        }

        _handler!.Writes.ShouldBeEmpty();
    }

    [Fact]
    public void AsksForADateOnlyAtTheEmptyField()
    {
        // Arrange
        IRenderedComponent<AdminBans> cut = OpenAddDialog([]);
        cut.Find($"{Dialog}-from").Change("2026-03-01");

        // Act
        cut.Find($"{Dialog} form").Submit();

        // Assert
        cut.Find($"{Dialog}-from").GetAttribute("aria-invalid").ShouldBe("false");
        cut.Find($"{Dialog}-to").GetAttribute("aria-invalid").ShouldBe("true");
        cut.FindAll($"{Dialog} .ban-field-error").Count.ShouldBe(1);
        _handler!.Writes.ShouldBeEmpty();
    }

    [Fact]
    public void ClearsTheMessages_WhenAFieldChanges()
    {
        // Arrange
        IRenderedComponent<AdminBans> cut = OpenAddDialog([]);
        cut.Find($"{Dialog} form").Submit();

        // Act
        cut.Find($"{Dialog}-from").Change("2026-03-01");

        // Assert
        cut.FindAll($"{Dialog} .ban-field-error").ShouldBeEmpty();
    }

    [Fact]
    public void RefusesFromAfterToAndSendsNothing()
    {
        // Arrange
        IRenderedComponent<AdminBans> cut = OpenAddDialog([]);
        cut.Find($"{Dialog}-from").Change("2026-03-02");
        cut.Find($"{Dialog}-to").Change("2026-03-01");

        // Act
        cut.Find($"{Dialog} form").Submit();

        // Assert
        cut.Find($"{Dialog} .edit-dialog-error[role='alert']").TextContent.ShouldBe("„Frá“ má ekki vera á eftir „Til“.");
        _handler!.Writes.ShouldBeEmpty();
    }

    [Fact]
    public void AddDialog_PostsTheDates_AlsoWhenBothAreTheSameDay()
    {
        // Arrange
        IRenderedComponent<AdminBans> cut = OpenAddDialog([]);
        cut.Find($"{Dialog}-from").Change("2026-03-01");
        cut.Find($"{Dialog}-to").Change("2026-03-01");

        // Act
        cut.Find($"{Dialog} form").Submit();

        // Assert
        Eventually.Assert(() => _handler!.Writes.ShouldBe(
            [(HttpMethod.Post, "/athletes/test-athlete/bans", """{"from":"2026-03-01","to":"2026-03-01"}""")]));
    }

    [Fact]
    public void CorrectDialog_PutsTheDatesToTheBan()
    {
        // Arrange
        IRenderedComponent<AdminBans> cut = OpenCorrectDialog([Later]);
        cut.Find($"{Dialog}-to").Change("2100-12-31");

        // Act
        cut.Find($"{Dialog} form").Submit();

        // Assert
        Eventually.Assert(() => _handler!.Writes.ShouldBe(
            [(HttpMethod.Put, "/athletes/test-athlete/bans/2", """{"from":"2026-03-01","to":"2100-12-31"}""")]));
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, ErrorCodes.BansDateOutOfRange, "Dagsetning þarf að vera á bilinu 01.01.1900 til 31.12.2100.")]
    [InlineData(HttpStatusCode.Conflict, ErrorCodes.BansDuplicate, "Keppnisbann fyrir þetta tímabil er þegar skráð.")]
    [InlineData(HttpStatusCode.BadRequest, ErrorCodes.BansFromDateAfterToDate, "„Frá“ má ekki vera á eftir „Til“.")]
    [InlineData(HttpStatusCode.NotFound, null, "Keppnisbannið fannst ekki.")]
    [InlineData(HttpStatusCode.InternalServerError, null, "Villa kom upp. Reyndu aftur síðar.")]
    public void ShowsWhyTheSaveFailedAndStaysOpenWithWhatWasTyped(HttpStatusCode status, string? errorCode, string message)
    {
        // Arrange
        IRenderedComponent<AdminBans> cut = OpenAddDialog([]);
        _handler!.RespondToNextWrite(status, errorCode);
        cut.Find($"{Dialog}-from").Change("2026-03-01");
        cut.Find($"{Dialog}-to").Change("2026-04-01");

        // Act
        cut.Find($"{Dialog} form").Submit();

        // Assert
        cut.WaitForAssertion(() => cut.Find($"{Dialog} .edit-dialog-error[role='alert']").TextContent.ShouldBe(message));
        cut.Find($"{Dialog}-from").GetAttribute("value").ShouldBe("2026-03-01");
        cut.Find($"{Dialog}-to").GetAttribute("value").ShouldBe("2026-04-01");
        _context.JSInterop.VerifyNotInvoke(CloseDialog);
        _changedCount.ShouldBe(0);
    }

    [Fact]
    public void Remove_AsksForConfirmationOnTheFirstPress()
    {
        // Arrange
        IRenderedComponent<AdminBans> cut = OpenCorrectDialog([Later]);
        cut.Find(Remove).TextContent.Trim().ShouldBe("Fjarlægja keppnisbann");

        // Act
        cut.Find(Remove).Click();

        // Assert
        cut.Find(Remove).TextContent.Trim().ShouldBe("Fjarlægja keppnisbannið 01.03.2026 – 28.02.2027?");
        _handler!.Writes.ShouldBeEmpty();
    }

    [Fact]
    public void Remove_DeletesTheBanOnTheSecondPress()
    {
        // Arrange
        IRenderedComponent<AdminBans> cut = OpenCorrectDialog([Later]);
        cut.Find(Remove).Click();

        // Act
        cut.Find(Remove).Click();

        // Assert
        Eventually.Assert(() => _handler!.Writes.ShouldBe([(HttpMethod.Delete, "/athletes/test-athlete/bans/2", null)]));
    }

    [Theory]
    [InlineData("add")]
    [InlineData("correct")]
    [InlineData("remove")]
    public void ClosesReloadsTheListAndReportsTheChange_AfterASuccessfulChange(string change)
    {
        // Arrange
        IRenderedComponent<AdminBans> cut = change == "add" ? OpenAddDialog([Later]) : OpenCorrectDialog([Later]);

        // Act
        if (change == "remove")
        {
            cut.Find(Remove).Click();
            cut.Find(Remove).Click();
        }
        else
        {
            cut.Find($"{Dialog}-from").Change("2026-03-01");
            cut.Find($"{Dialog}-to").Change("2026-04-01");
            cut.Find($"{Dialog} form").Submit();
        }

        // Assert
        Eventually.Assert(() => _changedCount.ShouldBe(1));
        _handler!.ListRequestCount.ShouldBe(2);
        _context.JSInterop.VerifyInvoke(CloseDialog).Arguments.ShouldBe(["ban-dialog"]);
    }

    [Theory]
    [InlineData("cancel")]
    [InlineData("escape")]
    public void ReloadsTheListOnce_WhenClosedAfterTheBanWasNotFound(string way)
    {
        // Arrange
        IRenderedComponent<AdminBans> cut = OpenCorrectDialog([Later]);
        _handler!.RespondToNextWrite(HttpStatusCode.NotFound);
        cut.Find($"{Dialog} form").Submit();
        cut.WaitForAssertion(() => cut.Find($"{Dialog} .edit-dialog-error"));
        _handler.Bans.Clear();

        // Act
        if (way == "cancel")
        {
            cut.Find(Cancel).Click();
        }
        else
        {
            cut.Find(Dialog).TriggerEvent("oncancel", EventArgs.Empty);
        }

        // Assert
        cut.WaitForAssertion(() => cut.Find(".bans-empty"));
        _handler.ListRequestCount.ShouldBe(2);
        _changedCount.ShouldBe(0);
    }

    [Fact]
    public void SendsNothing_WhenClosedWithoutANotFoundAnswer()
    {
        // Arrange
        IRenderedComponent<AdminBans> cut = OpenCorrectDialog([Later]);

        // Act
        cut.Find(Cancel).Click();

        // Assert
        _context.JSInterop.VerifyInvoke(CloseDialog);
        _handler!.Requests.Count.ShouldBe(1);
    }

    [Fact]
    public void SendsOneRequestAndDisablesTheButtons_WhileSaving()
    {
        // Arrange
        IRenderedComponent<AdminBans> cut = OpenCorrectDialog([Later]);
        TaskCompletionSource gate = new();
        _handler!.WriteGate = gate;

        // Act
        cut.Find($"{Dialog} form").Submit();
        cut.Find($"{Dialog} form").Submit();

        // Assert
        cut.Find(Submit).HasAttribute("disabled").ShouldBeTrue();
        cut.Find(Remove).HasAttribute("disabled").ShouldBeTrue();
        _handler.Writes.Count().ShouldBe(1);
        gate.SetResult();
    }

    [Fact]
    public void SendsOneDelete_WhenRemoveIsPressedAgainWhileItRuns()
    {
        // Arrange
        IRenderedComponent<AdminBans> cut = OpenCorrectDialog([Later]);
        TaskCompletionSource gate = new();
        _handler!.WriteGate = gate;
        cut.Find(Remove).Click();

        // Act
        cut.Find(Remove).Click();
        cut.Find(Remove).Click();

        // Assert
        cut.Find(Remove).HasAttribute("disabled").ShouldBeTrue();
        _handler.Writes.Count().ShouldBe(1);
        gate.SetResult();
    }

    public void Dispose()
    {
        _handler?.Dispose();
        _context.Dispose();
    }

    private IRenderedComponent<AdminBans> OpenAddDialog(List<AthleteBan> bans)
    {
        IRenderedComponent<AdminBans> cut = Render(bans);
        cut.WaitForAssertion(() => cut.FindAll(".ban-edit").Count.ShouldBe(bans.Count));
        cut.Find("#add-ban").Click();
        return cut;
    }

    private IRenderedComponent<AdminBans> OpenCorrectDialog(List<AthleteBan> bans)
    {
        IRenderedComponent<AdminBans> cut = Render(bans);
        cut.WaitForAssertion(() => cut.FindAll(".ban-edit").Count.ShouldBe(bans.Count));
        cut.FindAll(".ban-edit")[0].Click();
        return cut;
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private IRenderedComponent<AdminBans> Render(List<AthleteBan> bans, HttpStatusCode? listStatus = null, TaskCompletionSource? listGate = null, string? listBody = null)
    {
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        _handler = new BansMockHandler(bans) { ListGate = listGate, ListBody = listBody };

        if (listStatus is HttpStatusCode status)
        {
            _handler.RespondToNextList(status);
        }

        _context.Services.AddSingleton(new HttpClient(_handler) { BaseAddress = new Uri("http://localhost") });

        return _context.Render<AdminBans>(p => p
            .Add(c => c.Slug, "test-athlete")
            .Add(c => c.OnChanged, () => _changedCount++));
    }
}
