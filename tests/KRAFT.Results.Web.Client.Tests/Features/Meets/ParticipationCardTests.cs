using System.Net;
using System.Net.Http.Json;

using Bunit;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Countries;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Web.Client.Features.Meets;

using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Meets;

public sealed class ParticipationCardTests : IDisposable
{
    private const string ImageBaseUrl = "https://example.blob.core.windows.net/images";

    private readonly BunitContext _context = new();
    private readonly FakeHttpHandler _httpHandler = new();
    private readonly HttpClient _httpClient;

    public ParticipationCardTests()
    {
        _httpClient = new HttpClient(_httpHandler) { BaseAddress = new Uri("http://localhost") };
        _context.Services.AddSingleton(_httpClient);
        _context.AddAuthorization();
        _context.JSInterop.Mode = Bunit.JSRuntimeMode.Loose;

        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ImageBaseUrl"] = ImageBaseUrl,
            })
            .Build();
        _context.Services.AddSingleton(configuration);
    }

    [Fact]
    public async Task ExistingAttempt_WhenEdited_ShowsNewValueAfterSave()
    {
        // Arrange — participation with one existing squat attempt at 200 kg
        MeetParticipation participation = MakeParticipation(
            [new MeetAttempt(Discipline.Squat, 1, 200m, true)]);

        IRenderedComponent<ParticipationCard> cut = _context.Render<ParticipationCard>(
            p => p.Add(c => c.Participation, participation)
                  .Add(c => c.ShowIpfPoints, false)
                  .Add(c => c.ShowClub, false)
                  .Add(c => c.IncludedDisciplines, new Dictionary<Discipline, bool> { [Discipline.Squat] = true })
                  .Add(c => c.DesktopGridTemplate, "auto")
                  .Add(c => c.IsAdmin, true));

        // Act — click the pill to enter edit mode
        AngleSharp.Dom.IElement pillButton = cut.Find("button.pill-clickable");
        await cut.InvokeAsync(() => pillButton.Click());

        // Type a new value and blur to commit
        AngleSharp.Dom.IElement input = cut.Find("input.inline-attempt-input");
        await cut.InvokeAsync(() => input.Input("210"));
        await cut.InvokeAsync(() => input.Blur());

        // Assert — pill shows the new value, not the original 200,0
        cut.Find(".pill").TextContent.Trim().ShouldBe("210,0");
    }

    [Fact]
    public async Task ExistingAttempt_WhenReEdited_InputPreFillsWithSavedValue()
    {
        // Arrange — participation with one existing squat attempt at 200 kg
        MeetParticipation participation = MakeParticipation(
            [new MeetAttempt(Discipline.Squat, 1, 200m, true)]);

        IRenderedComponent<ParticipationCard> cut = _context.Render<ParticipationCard>(
            p => p.Add(c => c.Participation, participation)
                  .Add(c => c.ShowIpfPoints, false)
                  .Add(c => c.ShowClub, false)
                  .Add(c => c.IncludedDisciplines, new Dictionary<Discipline, bool> { [Discipline.Squat] = true })
                  .Add(c => c.DesktopGridTemplate, "auto")
                  .Add(c => c.IsAdmin, true));

        // First edit — change 200 → 210 and save
        AngleSharp.Dom.IElement pillButton = cut.Find("button.pill-clickable");
        await cut.InvokeAsync(() => pillButton.Click());

        AngleSharp.Dom.IElement input = cut.Find("input.inline-attempt-input");
        await cut.InvokeAsync(() => input.Input("210"));
        await cut.InvokeAsync(() => input.Blur());

        // Act — click the pill again to re-enter edit mode
        AngleSharp.Dom.IElement pillButtonAgain = cut.Find("button.pill-clickable");
        await cut.InvokeAsync(() => pillButtonAgain.Click());

        // Assert — input pre-fills with 210, not the original 200
        AngleSharp.Dom.IElement inputAgain = cut.Find("input.inline-attempt-input");
        inputAgain.GetAttribute("value").ShouldBe("210,0");
    }

    [Fact]
    public async Task ExistingAttempt_WhenFirstEdited_InputPreFillsWithCommaDecimal()
    {
        // Arrange — participation with one existing squat attempt at 147,5 kg
        MeetParticipation participation = MakeParticipation(
            [new MeetAttempt(Discipline.Squat, 1, 147.5m, true)]);

        IRenderedComponent<ParticipationCard> cut = _context.Render<ParticipationCard>(
            p => p.Add(c => c.Participation, participation)
                  .Add(c => c.ShowIpfPoints, false)
                  .Add(c => c.ShowClub, false)
                  .Add(c => c.IncludedDisciplines, new Dictionary<Discipline, bool> { [Discipline.Squat] = true })
                  .Add(c => c.DesktopGridTemplate, "auto")
                  .Add(c => c.IsAdmin, true));

        // Act — click the pill to enter edit mode for the first time
        AngleSharp.Dom.IElement pillButton = cut.Find("button.pill-clickable");
        await cut.InvokeAsync(() => pillButton.Click());

        // Assert — input pre-fills with Icelandic comma decimal, not a dot
        AngleSharp.Dom.IElement input = cut.Find("input.inline-attempt-input");
        input.GetAttribute("value").ShouldBe("147,5");
    }

    [Fact]
    public async Task WhenFailedAttemptIsEdited_InputPreFillsWithNegativeCommaForm()
    {
        // Arrange — participation with a failed squat attempt at 147.5 kg (IsGood = false)
        MeetParticipation participation = MakeParticipation(
            [new MeetAttempt(Discipline.Squat, 1, 147.5m, false)]);

        IRenderedComponent<ParticipationCard> cut = _context.Render<ParticipationCard>(
            p => p.Add(c => c.Participation, participation)
                  .Add(c => c.ShowIpfPoints, false)
                  .Add(c => c.ShowClub, false)
                  .Add(c => c.IncludedDisciplines, new Dictionary<Discipline, bool> { [Discipline.Squat] = true })
                  .Add(c => c.DesktopGridTemplate, "auto")
                  .Add(c => c.IsAdmin, true));

        // Act — click the pill to enter edit mode for the first time
        AngleSharp.Dom.IElement pillButton = cut.Find("button.pill-clickable");
        await cut.InvokeAsync(() => pillButton.Click());

        // Assert — input pre-fills with Icelandic negative comma decimal
        AngleSharp.Dom.IElement input = cut.Find("input.inline-attempt-input");
        input.GetAttribute("value").ShouldBe("-147,5");
    }

    [Fact]
    public async Task AttemptInput_WhenUserTypesDot_ParsesAndSavesCorrectly()
    {
        // Arrange — participation with no existing attempts
        MeetParticipation participation = MakeParticipation([]);

        IRenderedComponent<ParticipationCard> cut = _context.Render<ParticipationCard>(
            p => p.Add(c => c.Participation, participation)
                  .Add(c => c.ShowIpfPoints, false)
                  .Add(c => c.ShowClub, false)
                  .Add(c => c.IncludedDisciplines, new Dictionary<Discipline, bool> { [Discipline.Squat] = true })
                  .Add(c => c.DesktopGridTemplate, "auto")
                  .Add(c => c.IsAdmin, true));

        // Act — click an empty pill, type using dot decimal separator, then blur to save
        AngleSharp.Dom.IElement pillButton = cut.Find("button.pill-clickable");
        await cut.InvokeAsync(() => pillButton.Click());

        AngleSharp.Dom.IElement input = cut.Find("input.inline-attempt-input");
        await cut.InvokeAsync(() => input.Input("147.5"));
        await cut.InvokeAsync(() => input.Blur());

        // Assert — pill shows the comma form (no attempt-error visible)
        cut.FindAll(".attempt-error").Count.ShouldBe(0);
        cut.Find(".pill").TextContent.Trim().ShouldBe("147,5");
    }

    [Fact]
    public async Task AttemptInput_WhenUserTypesComma_ParsesAndSavesCorrectly()
    {
        // Arrange — participation with no existing attempts
        MeetParticipation participation = MakeParticipation([]);

        IRenderedComponent<ParticipationCard> cut = _context.Render<ParticipationCard>(
            p => p.Add(c => c.Participation, participation)
                  .Add(c => c.ShowIpfPoints, false)
                  .Add(c => c.ShowClub, false)
                  .Add(c => c.IncludedDisciplines, new Dictionary<Discipline, bool> { [Discipline.Squat] = true })
                  .Add(c => c.DesktopGridTemplate, "auto")
                  .Add(c => c.IsAdmin, true));

        // Act — click an empty pill, type using comma decimal separator, then blur to save
        AngleSharp.Dom.IElement pillButton = cut.Find("button.pill-clickable");
        await cut.InvokeAsync(() => pillButton.Click());

        AngleSharp.Dom.IElement input = cut.Find("input.inline-attempt-input");
        await cut.InvokeAsync(() => input.Input("147,5"));
        await cut.InvokeAsync(() => input.Blur());

        // Assert — pill shows the comma form (no attempt-error visible)
        cut.FindAll(".attempt-error").Count.ShouldBe(0);
        cut.Find(".pill").TextContent.Trim().ShouldBe("147,5");
    }

    [Fact]
    public void WhenShowClubTrue_AndClubHasLogo_RendersImgInsideNavLinkWithTitleAndAlt()
    {
        // Arrange
        MeetParticipation participation = MakeParticipationWithClub(
            club: "Þór",
            clubSlug: "thor",
            clubLogoImageFilename: "thor.png",
            attempts: []);

        // Act
        IRenderedComponent<ParticipationCard> cut = _context.Render<ParticipationCard>(
            p => p.Add(c => c.Participation, participation)
                  .Add(c => c.ShowIpfPoints, false)
                  .Add(c => c.ShowClub, true)
                  .Add(c => c.IncludedDisciplines, new Dictionary<Discipline, bool> { [Discipline.Squat] = true })
                  .Add(c => c.DesktopGridTemplate, "auto")
                  .Add(c => c.IsAdmin, false));

        // Assert
        AngleSharp.Dom.IElement navLink = cut.Find("a.p-club");
        navLink.GetAttribute("href").ShouldBe("/teams/thor");
        navLink.GetAttribute("title").ShouldBe("Þór");
        AngleSharp.Dom.IElement img = cut.Find(".p-club img");
        img.GetAttribute("alt").ShouldBe("Þór");
        cut.Find(".p-club .team-logo--sm").ShouldNotBeNull();
    }

    [Fact]
    public void WhenShowClubTrue_AndClubHasNoLogo_RendersClubNameText()
    {
        // Arrange
        MeetParticipation participation = MakeParticipationWithClub(
            club: "Þór",
            clubSlug: "thor",
            clubLogoImageFilename: null,
            attempts: []);

        // Act
        IRenderedComponent<ParticipationCard> cut = _context.Render<ParticipationCard>(
            p => p.Add(c => c.Participation, participation)
                  .Add(c => c.ShowIpfPoints, false)
                  .Add(c => c.ShowClub, true)
                  .Add(c => c.IncludedDisciplines, new Dictionary<Discipline, bool> { [Discipline.Squat] = true })
                  .Add(c => c.DesktopGridTemplate, "auto")
                  .Add(c => c.IsAdmin, false));

        // Assert
        AngleSharp.Dom.IElement navLink = cut.Find("a.p-club");
        navLink.GetAttribute("href").ShouldBe("/teams/thor");
        navLink.TextContent.Trim().ShouldContain("Þór");
        cut.FindAll(".p-club img").Count.ShouldBe(0);
        cut.Find(".p-club .team-logo--sm.team-logo--text").ShouldNotBeNull();
    }

    [Fact]
    public void WhenNotAdmin_AndAttemptMissing_RendersNeutralSkippedPill()
    {
        // Arrange
        MeetParticipation participation = MakeParticipation([]);

        // Act
        IRenderedComponent<ParticipationCard> cut = _context.Render<ParticipationCard>(
            p => p.Add(c => c.Participation, participation)
                  .Add(c => c.ShowIpfPoints, false)
                  .Add(c => c.IncludedDisciplines, new Dictionary<Discipline, bool> { [Discipline.Squat] = true })
                  .Add(c => c.DesktopGridTemplate, "auto")
                  .Add(c => c.IsAdmin, false));

        // Assert
        IReadOnlyList<AngleSharp.Dom.IElement> pills = cut.FindAll(".p-pills .pill");
        pills.Count.ShouldBe(3);
        pills.ShouldAllBe(e => e.ClassList.Contains("pill-skipped") && e.TextContent.Trim() == "–");
        cut.FindAll(".pill-bad").Count.ShouldBe(0);
    }

    [Fact]
    public void WhenAdminRoleButNotIsAdmin_RendersNoEditButton()
    {
        // Arrange
        _context.AddAuthorization().SetRoles("Admin");
        MeetParticipation participation = MakeParticipation([]);

        // Act
        IRenderedComponent<ParticipationCard> cut = _context.Render<ParticipationCard>(
            p => p.Add(c => c.Participation, participation)
                  .Add(c => c.ShowIpfPoints, false)
                  .Add(c => c.ShowClub, false)
                  .Add(c => c.IncludedDisciplines, new Dictionary<Discipline, bool> { [Discipline.Squat] = true })
                  .Add(c => c.DesktopGridTemplate, "auto")
                  .Add(c => c.IsAdmin, false));

        // Assert
        cut.FindAll("button.btn-edit-participant").Count.ShouldBe(0);
    }

    [Fact]
    public void WhenAdminRoleAndIsAdmin_RendersOneEditButton()
    {
        // Arrange
        _context.AddAuthorization().SetRoles("Admin");
        MeetParticipation participation = MakeParticipation([]);

        // Act
        IRenderedComponent<ParticipationCard> cut = _context.Render<ParticipationCard>(
            p => p.Add(c => c.Participation, participation)
                  .Add(c => c.ShowIpfPoints, false)
                  .Add(c => c.ShowClub, false)
                  .Add(c => c.IncludedDisciplines, new Dictionary<Discipline, bool> { [Discipline.Squat] = true })
                  .Add(c => c.DesktopGridTemplate, "auto")
                  .Add(c => c.IsAdmin, true));

        // Assert
        cut.FindAll("button.btn-edit-participant").ShouldHaveSingleItem().TextContent.ShouldBe("Breyta");
    }

    [Fact]
    public void WhenTotalIsRecord_RendersGoldTotalButtonWithMetAriaLabel()
    {
        // Arrange
        MeetParticipation participation = MakeRecordTotalParticipation(disqualified: false);

        // Act
        IRenderedComponent<ParticipationCard> cut = RenderReadOnly(participation);

        // Assert
        AngleSharp.Dom.IElement total = cut.Find(".p-total button.p-total-record");
        total.GetAttribute("type").ShouldBe("button");
        total.GetAttribute("aria-label").ShouldBe("300,0 kg – Met");
        total.TextContent.ShouldContain("300,0");
    }

    [Fact]
    public void WhenTotalIsRecord_TooltipListsEveryTotalRecordCategory()
    {
        // Arrange
        MeetParticipation participation = MakeRecordTotalParticipation(disqualified: false);

        // Act
        IRenderedComponent<ParticipationCard> cut = RenderReadOnly(participation);

        // Assert
        AngleSharp.Dom.IElement total = cut.Find("button.p-total-record");
        AngleSharp.Dom.IElement tip = cut.Find(".p-total [role=tooltip]");
        total.GetAttribute("aria-describedby").ShouldBe(tip.Id);
        tip.QuerySelectorAll(".tip-line").Select(l => l.TextContent).ShouldBe(
            ["Met: Öldungaflokkur 3, Öldungaflokkur 4"]);
    }

    [Fact]
    public void WhenGoldTotalIsTapped_OpensTooltip()
    {
        // Arrange
        IRenderedComponent<ParticipationCard> cut = RenderReadOnly(MakeRecordTotalParticipation(disqualified: false));

        // Act
        cut.Find("button.p-total-record").Click();

        // Assert
        cut.Find("button.p-total-record").GetAttribute("aria-expanded").ShouldBe("true");
        cut.Find(".p-total [role=tooltip]").ClassList.ShouldContain("tip-open");
    }

    [Fact]
    public void WhenTotalIsNotRecord_RendersPlainTotal()
    {
        // Arrange
        MeetParticipation participation = MakeRecordTotalParticipation(disqualified: false) with
        {
            TotalRecordAgeCategories = [],
        };

        // Act
        IRenderedComponent<ParticipationCard> cut = RenderReadOnly(participation);

        // Assert
        cut.FindAll("button.p-total-record").Count.ShouldBe(0);
        cut.Find(".p-total").TextContent.ShouldContain("300,0");
    }

    [Fact]
    public void WhenDisqualified_TotalRecordIsNotShown()
    {
        // Arrange
        MeetParticipation participation = MakeRecordTotalParticipation(disqualified: true);

        // Act
        IRenderedComponent<ParticipationCard> cut = RenderReadOnly(participation);

        // Assert
        cut.FindAll("button.p-total-record").Count.ShouldBe(0);
    }

    [Fact]
    public void WhenAttemptIsRecord_ReadOnlyCardRendersGoldPillWithCategories()
    {
        // Arrange
        MeetAttempt attempt = new(Discipline.Squat, 1, 200m, true)
        {
            RecordAgeCategories = ["Opinn flokkur"],
        };
        MeetParticipation participation = MakeParticipation([attempt]);

        // Act
        IRenderedComponent<ParticipationCard> cut = RenderReadOnly(participation);

        // Assert
        cut.Find(".p-pills button.pill-record [role=tooltip]").TextContent.ShouldBe("Met: Opinn flokkur");
    }

    [Fact]
    public void ShowsFlagAndCode_WhenMeetIsInternational()
    {
        // Arrange
        MeetParticipation participation = MakeParticipationWithClub(
            "Ármann", "armann", null, [new MeetAttempt(Discipline.Squat, 1, 200m, true)]);

        // Act
        IRenderedComponent<ParticipationCard> cut = RenderCard(participation, showClub: true, isInternational: true);

        // Assert
        cut.Find(".p-club .country-flag").GetAttribute("title").ShouldBe("Ísland");
        cut.Find(".p-club .country-flag img.country-flag-image").GetAttribute("src").ShouldBe("/images/flags/is.svg");
        cut.FindAll(".p-club .country-flag-code").Count.ShouldBe(0);
        cut.FindAll("a.p-club").Count.ShouldBe(0);
    }

    [Fact]
    public void ShowsFlagAndCode_WhenMeetIsInternationalAndLifterHasNoClub()
    {
        // Arrange
        MeetParticipation participation = MakeParticipation([new MeetAttempt(Discipline.Squat, 1, 200m, true)]);

        // Act
        IRenderedComponent<ParticipationCard> cut = RenderCard(participation, showClub: false, isInternational: true);

        // Assert
        cut.Find(".p-club .country-flag").GetAttribute("title").ShouldBe("Ísland");
        cut.Find(".p-club .country-flag img.country-flag-image").GetAttribute("src").ShouldBe("/images/flags/is.svg");
        cut.FindAll(".p-club .country-flag-code").Count.ShouldBe(0);
    }

    [Fact]
    public void ShowsClubAndNoFlag_WhenMeetIsDomestic()
    {
        // Arrange
        MeetParticipation participation = MakeParticipationWithClub(
            "Ármann", "armann", null, [new MeetAttempt(Discipline.Squat, 1, 200m, true)]);

        // Act
        IRenderedComponent<ParticipationCard> cut = RenderCard(participation, showClub: true, isInternational: false);

        // Assert
        cut.Find("a.p-club").GetAttribute("href").ShouldBe("/teams/armann");
        cut.FindAll(".country-flag").Count.ShouldBe(0);
    }

    [Theory]
    [InlineData("blur")]
    [InlineData("Enter")]
    [InlineData("Tab")]
    public async Task FilledAttempt_WhenEmptiedAndLeft_SendsDeleteForThatAttempt(string leaveBy)
    {
        // Arrange
        IRenderedComponent<ParticipationCard> cut = RenderAdminCard(
            MakeParticipation([new MeetAttempt(Discipline.Squat, 2, 200m, true)]));
        AngleSharp.Dom.IElement input = await OpenAttemptInputAsync(cut, round: 2);

        // Act
        await cut.InvokeAsync(() => input.Input(string.Empty));
        await LeaveAsync(cut, input, leaveBy);

        // Assert
        _httpHandler.Requests.ShouldContain((HttpMethod.Delete, $"/meets/1/participants/1/attempts/{(int)Discipline.Squat}/2"));
    }

    [Fact]
    public async Task FilledAttempt_WhenEmptied_ShowsEmptyPill()
    {
        // Arrange
        IRenderedComponent<ParticipationCard> cut = RenderAdminCard(
            MakeParticipation([new MeetAttempt(Discipline.Squat, 1, 200m, true)]));
        AngleSharp.Dom.IElement input = await OpenAttemptInputAsync(cut, round: 1);

        // Act
        await cut.InvokeAsync(() => input.Input(string.Empty));
        await cut.InvokeAsync(() => input.Blur());

        // Assert
        cut.FindAll(".pill")[0].TextContent.ShouldNotContain("200");
        cut.FindAll(".attempt-error").Count.ShouldBe(0);
    }

    [Fact]
    public async Task FilledAttempt_WhenEmptiedBeforeAHigherLaterRound_SendsDeleteWithoutOrderCheck()
    {
        // Arrange
        IRenderedComponent<ParticipationCard> cut = RenderAdminCard(MakeParticipation(
        [
            new MeetAttempt(Discipline.Squat, 1, 200m, true),
            new MeetAttempt(Discipline.Squat, 2, 210m, true),
        ]));
        AngleSharp.Dom.IElement input = await OpenAttemptInputAsync(cut, round: 2);

        // Act
        await cut.InvokeAsync(() => input.Input(string.Empty));
        await cut.InvokeAsync(() => input.Blur());

        // Assert
        cut.FindAll(".attempt-error").Count.ShouldBe(0);
        _httpHandler.Requests.ShouldContain((HttpMethod.Delete, $"/meets/1/participants/1/attempts/{(int)Discipline.Squat}/2"));
    }

    [Fact]
    public async Task FilledAttempt_WhenDeleted_ShowsRefreshedTotalAndNotifiesParent()
    {
        // Arrange
        MeetParticipation participation = MakeParticipation(
            [new MeetAttempt(Discipline.Squat, 1, 200m, true), new MeetAttempt(Discipline.Squat, 2, 210m, true)]) with { Total = 210m };
        _httpHandler.Refreshed = participation with { Total = 200m, Attempts = [new MeetAttempt(Discipline.Squat, 1, 200m, true)] };
        int parentNotified = 0;

        IRenderedComponent<ParticipationCard> cut = _context.Render<ParticipationCard>(
            p => p.Add(c => c.Participation, participation)
                  .Add(c => c.ShowIpfPoints, false)
                  .Add(c => c.ShowClub, false)
                  .Add(c => c.IncludedDisciplines, new Dictionary<Discipline, bool> { [Discipline.Squat] = true })
                  .Add(c => c.DesktopGridTemplate, "auto")
                  .Add(c => c.IsAdmin, true)
                  .Add(c => c.OnBodyWeightUpdated, () => parentNotified++));
        AngleSharp.Dom.IElement input = await OpenAttemptInputAsync(cut, round: 2);

        // Act
        await cut.InvokeAsync(() => input.Input(string.Empty));
        await cut.InvokeAsync(() => input.Blur());

        // Assert
        cut.Find(".p-total").TextContent.ShouldContain("200,0");
        parentNotified.ShouldBe(1);
    }

    [Fact]
    public async Task FilledAttempt_WhenEscapePressed_SendsNoRequest()
    {
        // Arrange
        IRenderedComponent<ParticipationCard> cut = RenderAdminCard(
            MakeParticipation([new MeetAttempt(Discipline.Squat, 1, 200m, true)]));
        AngleSharp.Dom.IElement input = await OpenAttemptInputAsync(cut, round: 1);

        // Act
        await cut.InvokeAsync(() => input.Input(string.Empty));
        await cut.InvokeAsync(() => input.KeyDown(new KeyboardEventArgs { Key = "Escape" }));

        // Assert
        _httpHandler.Requests.ShouldBeEmpty();
        cut.FindAll(".pill")[0].TextContent.Trim().ShouldBe("200,0");
    }

    [Fact]
    public async Task EmptyAttempt_WhenLeftEmpty_SendsNoRequest()
    {
        // Arrange
        IRenderedComponent<ParticipationCard> cut = RenderAdminCard(MakeParticipation([]));
        AngleSharp.Dom.IElement input = await OpenAttemptInputAsync(cut, round: 1);

        // Act
        await cut.InvokeAsync(() => input.Blur());

        // Assert
        _httpHandler.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task FilledAttempt_WhenDeleteIsRejected_KeepsPreviousValueAndReportsError()
    {
        // Arrange
        _httpHandler.DeleteStatus = HttpStatusCode.InternalServerError;
        string? reportedError = null;
        IRenderedComponent<ParticipationCard> cut = RenderAdminCard(
            MakeParticipation([new MeetAttempt(Discipline.Squat, 1, 200m, true)]),
            error => reportedError = error);
        AngleSharp.Dom.IElement input = await OpenAttemptInputAsync(cut, round: 1);

        // Act
        await cut.InvokeAsync(() => input.Input(string.Empty));
        await cut.InvokeAsync(() => input.Blur());

        // Assert
        cut.FindAll(".pill")[0].TextContent.Trim().ShouldBe("200,0");
        reportedError.ShouldBe("Villa kom upp. Reyndu aftur.");
    }

    [Fact]
    public async Task FilledAttempt_WhenDeleteCannotReachServer_KeepsPreviousValueAndReportsError()
    {
        // Arrange
        _httpHandler.ThrowOnDelete = true;
        string? reportedError = null;
        IRenderedComponent<ParticipationCard> cut = RenderAdminCard(
            MakeParticipation([new MeetAttempt(Discipline.Squat, 1, 200m, true)]),
            error => reportedError = error);
        AngleSharp.Dom.IElement input = await OpenAttemptInputAsync(cut, round: 1);

        // Act
        await cut.InvokeAsync(() => input.Input(string.Empty));
        await cut.InvokeAsync(() => input.Blur());

        // Assert
        cut.FindAll(".pill")[0].TextContent.Trim().ShouldBe("200,0");
        reportedError.ShouldBe("Villa kom upp. Reyndu aftur.");
    }

    [Fact]
    public async Task Breyta_WhenSaved_SendsOnePatchForTheParticipation()
    {
        // Arrange
        _context.AddAuthorization().SetRoles("Admin");
        IRenderedComponent<ParticipationCard> cut = RenderAdminCard(MakeParticipation([]));
        await cut.Find("button.btn-edit-participant").ClickAsync(new MouseEventArgs());
        _httpHandler.Requests.Clear();

        // Act
        await cut.Find("#edit-participant-1-weight").InputAsync(new Microsoft.AspNetCore.Components.ChangeEventArgs { Value = "82,5" });
        await cut.Find(".edit-participant-dialog form").SubmitAsync();

        // Assert
        _httpHandler.Requests.Where(r => r.Method == HttpMethod.Patch).ShouldHaveSingleItem().Path.ShouldBe("/meets/1/participations/1");
    }

    [Fact]
    public async Task Breyta_WhenRemoveClickedTwice_DeletesParticipantAndNotifiesParent()
    {
        // Arrange
        _context.AddAuthorization().SetRoles("Admin");
        int removed = 0;
        IRenderedComponent<ParticipationCard> cut = _context.Render<ParticipationCard>(
            p => p.Add(c => c.Participation, MakeParticipation([]))
                  .Add(c => c.ShowIpfPoints, false)
                  .Add(c => c.ShowClub, false)
                  .Add(c => c.IncludedDisciplines, new Dictionary<Discipline, bool> { [Discipline.Squat] = true })
                  .Add(c => c.DesktopGridTemplate, "auto")
                  .Add(c => c.IsAdmin, true)
                  .Add(c => c.OnParticipantRemoved, () => removed++));
        await cut.Find("button.btn-edit-participant").ClickAsync(new MouseEventArgs());

        // Act
        await cut.Find(".edit-dialog-remove").ClickAsync(new MouseEventArgs());
        bool deletedAfterFirstClick = _httpHandler.Requests.Any(r => r.Method == HttpMethod.Delete);
        await cut.Find(".edit-dialog-remove").ClickAsync(new MouseEventArgs());

        // Assert
        deletedAfterFirstClick.ShouldBeFalse();
        _httpHandler.Requests.Where(r => r.Method == HttpMethod.Delete).ShouldHaveSingleItem().Path.ShouldBe("/meets/1/participants/1");
        removed.ShouldBe(1);
    }

    public void Dispose()
    {
        _context.Dispose();
        _httpClient.Dispose();
        _httpHandler.Dispose();
    }

    private static MeetParticipation MakeRecordTotalParticipation(bool disqualified) =>
        MakeParticipation([new MeetAttempt(Discipline.Squat, 1, 300m, true)]) with
        {
            Total = 300m,
            Disqualified = disqualified,
            TotalRecordAgeCategories = ["Öldungaflokkur 3", "Öldungaflokkur 4"],
        };

    private static MeetParticipation MakeParticipation(IEnumerable<MeetAttempt> attempts) =>
        new(
            ParticipationId: 1,
            MeetId: 1,
            Rank: 1,
            Athlete: "Jón Jónsson",
            AthleteSlug: "jon-jonsson",
            Gender: "M",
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
            Attempts: attempts);

    private static MeetParticipation MakeParticipationWithClub(
        string club,
        string clubSlug,
        string? clubLogoImageFilename,
        IEnumerable<MeetAttempt> attempts) =>
        new(
            ParticipationId: 2,
            MeetId: 1,
            Rank: 1,
            Athlete: "Jón Jónsson",
            AthleteSlug: "jon-jonsson",
            Gender: "M",
            YearOfBirth: 1990,
            AgeCategory: "Open",
            AgeCategorySlug: "open",
            WeightCategory: "83",
            Club: club,
            ClubSlug: clubSlug,
            ClubLogoImageFilename: clubLogoImageFilename,
            Country: new ParticipationCountry("ISL", "IS", "Ísland"),
            BodyWeight: 82.5m,
            Total: 0m,
            IpfPoints: 0m,
            Disqualified: false,
            Attempts: attempts);

    private static async Task LeaveAsync(IRenderedComponent<ParticipationCard> cut, AngleSharp.Dom.IElement input, string leaveBy)
    {
        if (leaveBy == "blur")
        {
            await cut.InvokeAsync(() => input.Blur());
            return;
        }

        await cut.InvokeAsync(() => input.KeyDown(new KeyboardEventArgs { Key = leaveBy }));
    }

    private static async Task<AngleSharp.Dom.IElement> OpenAttemptInputAsync(IRenderedComponent<ParticipationCard> cut, int round)
    {
        AngleSharp.Dom.IElement pill = cut.FindAll("button.pill-clickable")[round - 1];
        await cut.InvokeAsync(() => pill.Click());
        return cut.Find("input.inline-attempt-input");
    }

    private IRenderedComponent<ParticipationCard> RenderAdminCard(MeetParticipation participation, Action<string>? onSaveError = null) =>
        _context.Render<ParticipationCard>(
            p => p.Add(c => c.Participation, participation)
                  .Add(c => c.ShowIpfPoints, false)
                  .Add(c => c.ShowClub, false)
                  .Add(c => c.IncludedDisciplines, new Dictionary<Discipline, bool> { [Discipline.Squat] = true })
                  .Add(c => c.DesktopGridTemplate, "auto")
                  .Add(c => c.IsAdmin, true)
                  .Add(c => c.OnSaveError, onSaveError ?? (_ => { })));

    private IRenderedComponent<ParticipationCard> RenderReadOnly(MeetParticipation participation) =>
        _context.Render<ParticipationCard>(
            p => p.Add(c => c.Participation, participation)
                  .Add(c => c.ShowIpfPoints, false)
                  .Add(c => c.ShowClub, false)
                  .Add(c => c.IncludedDisciplines, new Dictionary<Discipline, bool> { [Discipline.Squat] = true })
                  .Add(c => c.DesktopGridTemplate, "auto")
                  .Add(c => c.IsAdmin, false));

    private IRenderedComponent<ParticipationCard> RenderCard(
        MeetParticipation participation, bool showClub, bool isInternational) =>
        _context.Render<ParticipationCard>(
            p => p.Add(c => c.Participation, participation)
                  .Add(c => c.ShowIpfPoints, false)
                  .Add(c => c.ShowClub, showClub)
                  .Add(c => c.IsInternational, isInternational)
                  .Add(c => c.IncludedDisciplines, new Dictionary<Discipline, bool> { [Discipline.Squat] = true })
                  .Add(c => c.DesktopGridTemplate, "auto"));

    private sealed class FakeHttpHandler : HttpMessageHandler
    {
        public List<(HttpMethod Method, string Path)> Requests { get; } = [];

        public HttpStatusCode DeleteStatus { get; set; } = HttpStatusCode.NoContent;

        public bool ThrowOnDelete { get; set; }

        public MeetParticipation? Refreshed { get; set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Requests.Add((request.Method, request.RequestUri!.AbsolutePath));

            if (request.Method == HttpMethod.Delete)
            {
                if (ThrowOnDelete)
                {
                    throw new HttpRequestException("Connection refused");
                }

                return Task.FromResult(new HttpResponseMessage(DeleteStatus));
            }

            // Without a refreshed participation the GET (refresh) fails, so RefreshParticipation is silently ignored
            if (request.Method == HttpMethod.Get)
            {
                return Task.FromResult(Refreshed is null
                    ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
                    : new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(Refreshed) });
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        }
    }
}
