using System.Net;
using System.Reflection;

using AngleSharp.Dom;

using Bunit;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Countries;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.Web.Client.Features.Auth;
using KRAFT.Results.Web.Client.Features.Meets;
using KRAFT.Results.Web.Client.Features.Meets.Components.Entry;
using KRAFT.Results.Web.Client.Tests.Features.Auth;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Meets;

public sealed class MeetResultsEntryPageTests : IDisposable
{
    private const string ConfirmIdentifier = "confirm";

    private static readonly MeetAttempt[] RaisedSquats =
    [
        new(Discipline.Squat, 1, 200m, true),
        new(Discipline.Squat, 2, 210m, true),
    ];

    private static readonly MeetAttempt[] EveryAttempt =
    [
        .. from discipline in new[] { Discipline.Squat, Discipline.Bench, Discipline.Deadlift }
           from round in new short[] { 1, 2, 3 }
           select new MeetAttempt(discipline, round, 200m + (10 * round), true),
    ];

    private readonly BunitContext _context = new();
    private readonly ManualTimeProvider _time = new();
    private readonly AttemptWrites _writes = new();

    [Fact]
    public void RequiresAdminRole()
    {
        // Arrange
        AuthorizeAttribute? attribute = typeof(MeetResultsEntryPage).GetCustomAttribute<AuthorizeAttribute>();

        // Act

        // Assert
        attribute.ShouldNotBeNull();
        attribute.Roles.ShouldBe("Admin");
    }

    [Fact]
    public void ShowsLiftersAwaitingWeighIn_WhenRegisteredLiftersHaveNoParticipation()
    {
        // Arrange
        RegisterAdmin(
            [MakeParticipation(1, "Jón Jónsson")],
            awaitingWeighIn: [new AwaitingWeighInLifter("oskar", "Óskar Ólafsson", "junior", "Unglingaflokkur", 4, "74", "Massi")]);

        // Act
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".awaiting-weigh-in h2").TextContent.ShouldBe("Bíða vigtunar"));
        cut.Find(".awaiting-weigh-in .claim-row-title").TextContent.ShouldBe("Óskar Ólafsson");
    }

    [Fact]
    public void LeavesOutAwaitingWeighIn_WhenNobodyWaits()
    {
        // Arrange
        RegisterAdmin([MakeParticipation(1, "Jón Jónsson")]);

        // Act
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".entry-row").Count.ShouldBeGreaterThan(0));
        cut.FindAll(".awaiting-weigh-in").ShouldBeEmpty();
    }

    [Fact]
    public void ShowsMeetTitleHeadingAndEntryLine_WhenLoaded()
    {
        // Arrange
        RegisterAdmin([MakeParticipation(1, "Jón Jónsson")]);

        // Act
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("h1").TextContent.ShouldBe("Test Meet");
            cut.Find(".meet-line span").TextContent.Trim().ShouldBe("Skráning úrslita, 15.03.2024, Reykjavík");
        });
    }

    [Fact]
    public void ShowsOnlyAdminsSeeResultsAndEditLink_WhenMeetIsUnpublished()
    {
        // Arrange
        RegisterAdmin([], publishedResults: false);

        // Act
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() =>
        {
            IElement visibility = cut.FindAll(".meet-line span")[1];
            visibility.TextContent.ShouldContain("Aðeins stjórnendur sjá úrslitin");
            visibility.QuerySelector("a")!.GetAttribute("href").ShouldBe("/meets/test-meet/edit");
            visibility.QuerySelector("a")!.TextContent.ShouldBe("Breyta móti");
        });
    }

    [Fact]
    public void ShowsEveryoneSeesResults_WhenMeetIsPublished()
    {
        // Arrange
        RegisterAdmin([]);

        // Act
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".meet-line span")[1].TextContent.ShouldContain("Allir sjá úrslitin"));
    }

    [Fact]
    public void ShowsTheMeetBarWithSkraUrslitCurrent_InPlaceOfTheLinkBack()
    {
        // Arrange
        RegisterAdmin([], management: new MeetManagement(true, false, false, [], true, true));

        // Act
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll("nav.meet-bar a").Count.ShouldBe(4));
        cut.FindAll("nav.meet-bar a").Select(a => (a.TextContent, a.GetAttribute("href"))).ShouldBe(
            [("Mótssíða", "/meets/test-meet"), ("Skráningar", "/meets/test-meet/registrations"), ("Skrá úrslit", "/meets/test-meet/results"), ("Breyta", "/meets/test-meet/edit")]);
        cut.Find("nav.meet-bar a[aria-current='page']").TextContent.ShouldBe("Skrá úrslit");
        cut.FindAll("a").ShouldNotContain(a => a.TextContent == "Til baka á mótssíðu");
        cut.Find(".meet-line a").TextContent.ShouldBe("Breyta móti");
    }

    [Fact]
    public void ShowsClubFieldWithoutRequestingClubOptions_WhenMeetIsDomestic()
    {
        // Arrange
        List<string> paths = RegisterAdmin([MakeParticipation(1, "Jón Jónsson")]);

        // Act
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".add-participant-form").ShouldNotBeNull());
        cut.FindAll("#team-input").Count.ShouldBe(1);
        paths.ShouldNotContain("/teams/options");
    }

    [Fact]
    public void HidesClubFieldAndSkipsClubOptions_WhenMeetIsInternational()
    {
        // Arrange
        List<string> paths = RegisterAdmin([MakeParticipation(1, "Jón Jónsson")], isInternational: true);

        // Act
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".add-participant-form").ShouldNotBeNull());
        cut.FindAll("#team-input").Count.ShouldBe(0);
        cut.Find("#add-participant-fields").InnerHtml.ShouldNotContain("Félag");
        paths.ShouldNotContain("/teams/options");
    }

    [Fact]
    public void ShowsFlagAndLandHeader_WhenMeetIsInternationalAndNoLifterHasClub()
    {
        // Arrange
        RegisterAdmin([MakeParticipation(1, "Jón Jónsson")], isInternational: true);

        // Act
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find(".entry-club .country-flag").GetAttribute("title").ShouldBe("Ísland");
            cut.Find(".entry-club .country-flag img.country-flag-image").GetAttribute("src").ShouldBe("/images/flags/is.svg");
            cut.FindAll(".entry-club .country-flag-code").Count.ShouldBe(0);
            cut.Find(".entry-table thead").TextContent.ShouldContain("Land");
        });
    }

    [Fact]
    public void ShowsNoFlagAndFelagHeader_WhenMeetIsDomestic()
    {
        // Arrange
        MeetParticipation participation = MakeParticipation(1, "Jón Jónsson") with
        {
            Club = "Ármann",
            ClubSlug = "armann",
        };
        RegisterAdmin([participation]);
        RegisterConfiguration();

        // Act
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".entry-row").Count.ShouldBe(1));
        cut.FindAll(".country-flag").Count.ShouldBe(0);
        cut.FindAll(".entry-table thead th")[3].TextContent.Trim().ShouldBe("Félag");
        cut.Find(".entry-club").TextContent.ShouldContain("Ármann");
    }

    [Fact]
    public void ShowsEmptyMeetMessageAndAddForm_WhenMeetHasNoParticipants()
    {
        // Arrange
        RegisterAdmin([]);

        // Act
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find(".add-participant-form").ShouldNotBeNull();
            cut.FindAll(".entry-row").Count.ShouldBe(0);
            cut.Find(".entry-empty").TextContent.ShouldBe("Engir keppendur eru skráðir enn. Leitaðu að nafni hér fyrir ofan til að bæta við þeim fyrsta.");
        });
    }

    [Fact]
    public void ShowsOneEditButtonAndNoRemoveButton_ForEachLifter()
    {
        // Arrange
        RegisterAdmin([MakeParticipation(1, "Jón Jónsson"), MakeParticipation(2, "Gunnar Gunnarsson")]);

        // Act
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.FindAll("button.btn-edit-participant").Select(b => b.TextContent).ShouldBe(["Breyta", "Breyta"]);
            cut.FindAll("button.btn-remove-participant").ShouldBeEmpty();
            cut.FindAll("button.btn-edit-weight").ShouldBeEmpty();
        });
    }

    [Fact]
    public void ShowsOnlyYearOfBirthUnderName_WhenThereIsNoBodyWeight()
    {
        // Arrange
        RegisterAdmin([MakeParticipation(1, "Jón Jónsson") with { BodyWeight = null }]);

        // Act
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".entry-meta").TextContent.ShouldBe("1990"));
    }

    [Fact]
    public void ShowsAndEditsBodyWeight_WhenMeetHidesBodyWeight()
    {
        // Arrange
        RegisterAdmin([MakeParticipation(1, "Jón Jónsson")], showBodyWeight: false);

        // Act
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find(".entry-meta").TextContent.ShouldBe("1990 · 82,50 kg");
            cut.FindAll("button.btn-edit-participant").Count.ShouldBe(1);
        });
    }

    [Fact]
    public void ShowsThreeOpenFieldsForEachMeetDiscipline_WhenNoAttemptIsTyped()
    {
        // Arrange
        RegisterAdmin([MakeParticipation(1, "Jón Jónsson")]);

        // Act
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll("input.attempt-input").Select(i => i.GetAttribute("data-slot")).ShouldBe(
            ["1-1", "1-2", "1-3", "2-1", "2-2", "2-3", "3-1", "3-2", "3-3"]));
    }

    [Fact]
    public void SetsUpAttemptEntryInTheBrowser_WhenLoaded()
    {
        // Arrange
        RegisterAdmin([MakeParticipation(1, "Jón Jónsson")]);

        // Act
        RenderPage();

        // Assert
        Eventually.Assert(() => _context.JSInterop.Invocations.Select(i => i.Identifier).ShouldContain("Kraftresults.setupAttemptEntry"));
    }

    [Fact]
    public void SetsUpAttemptEntryInTheBrowser_WhenTheMeetLoadsAfterTheFirstRender()
    {
        // Arrange
        RegisterAdmin([MakeParticipation(1, "Jón Jónsson")], responseDelay: TimeSpan.FromMilliseconds(50));

        // Act
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll("input.attempt-input").ShouldNotBeEmpty());
        Eventually.Assert(() => _context.JSInterop.Invocations.Select(i => i.Identifier).ShouldContain("Kraftresults.setupAttemptEntry"));
    }

    [Fact]
    public void GroupsLiftersByAgeCategoryAndGenderThenWeightClass_InMeetPageOrder()
    {
        // Arrange
        RegisterAdmin(
        [
            MakeParticipation(1, "Opin Kona", gender: "F", ageCategory: "Open", ageCategorySlug: "open", weightCategory: "63", bodyWeight: 62m),
            MakeParticipation(2, "Opinn Þungur", gender: "M", ageCategory: "Open", ageCategorySlug: "open", weightCategory: "93", bodyWeight: 92m),
            MakeParticipation(3, "Opinn Léttur", gender: "M", ageCategory: "Open", ageCategorySlug: "open", weightCategory: "83", bodyWeight: 82m),
            MakeParticipation(4, "Ungur Maður", gender: "M", ageCategory: "Junior", ageCategorySlug: "junior", weightCategory: "74", bodyWeight: 73m),
        ]);

        // Act
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.FindAll(".entry-group > h2").Select(h => h.TextContent).ShouldBe(
                ["M — Junior", "M — Open", "F — Open"]);
            cut.FindAll(".entry-class").Select(h => h.TextContent).ShouldBe(
                ["74 kg", "83 kg", "93 kg", "63 kg"]);
            cut.FindAll(".entry-athlete").Select(n => n.TextContent).ShouldBe(
                ["Ungur Maður", "Opinn Léttur", "Opinn Þungur", "Opin Kona"]);
        });
    }

    [Fact]
    public void ListsEachLifterOnceInTheirOwnAgeCategory_AtMeetWithOpenAndAgeClasses()
    {
        // Arrange
        RegisterAdmin(
        [
            MakeParticipation(1, "Opinn Maður", ageCategory: "Open", ageCategorySlug: "open"),
            MakeParticipation(2, "Ungur Maður", ageCategory: "Junior", ageCategorySlug: "junior"),
        ],
        resultMode: "AgeCategoriesAndOpen");

        // Act
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.FindAll(".entry-group > h2").Select(h => h.TextContent).ShouldBe(["M — Junior", "M — Open"]);
            cut.FindAll(".entry-athlete").Select(n => n.TextContent).ShouldBe(["Ungur Maður", "Opinn Maður"]);
        });
    }

    [Fact]
    public async Task ShowsAllSavedAboveTheTable_WhenLoaded()
    {
        // Arrange
        RegisterAdmin([MakeParticipation(1, "Jón Jónsson")]);

        // Act
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();

        // Assert
        await cut.WaitForAssertionAsync(() => cut.Find(".entry-status-row [role='status']").TextContent.Trim().ShouldBe("Allt vistað"));
        cut.FindComponent<NavigationLock>().Instance.ConfirmExternalNavigation.ShouldBeFalse();
    }

    [Fact]
    public async Task CountsValuesThatFailTheChecksAsUnsaved()
    {
        // Arrange
        RegisterAdmin([MakeParticipation(1, "Jón Jónsson"), MakeParticipation(2, "Gunnar Gunnarsson")]);
        IRenderedComponent<MeetResultsEntryPage> cut = await RenderLoadedPageAsync();
        await CommitAsync(cut, 1, Discipline.Squat, 1, "abc");

        // Act
        await CommitAsync(cut, 2, Discipline.Bench, 1, "xyz");

        // Assert
        await cut.WaitForAssertionAsync(() => StatusText(cut).ShouldBe("2 óvistaðar"));
        _writes.Sent.ShouldBeEmpty();
    }

    [Fact]
    public async Task ShowsSaving_WhileASaveIsOnItsWay()
    {
        // Arrange
        RegisterAdmin([MakeParticipation(1, "Jón Jónsson")]);
        IRenderedComponent<MeetResultsEntryPage> cut = await RenderLoadedPageAsync();
        TaskCompletionSource answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _writes.Hold = answer.Task;

        // Act
        Task commit = CommitAsync(cut, 1, Discipline.Squat, 1, "200");
        await cut.WaitForAssertionAsync(() => StatusText(cut).ShouldBe("Vista…"));
        answer.SetResult();
        await commit;

        // Assert
        await cut.WaitForAssertionAsync(() => StatusText(cut).ShouldBe("Allt vistað"));
    }

    [Fact]
    public async Task OffersRetryOnlyOnceTheAutomaticRetriesAreUsedUp()
    {
        // Arrange
        RegisterAdmin([MakeParticipation(1, "Jón Jónsson")]);
        IRenderedComponent<MeetResultsEntryPage> cut = await RenderLoadedPageAsync();
        _writes.Status = HttpStatusCode.InternalServerError;
        _ = CommitAsync(cut, 1, Discipline.Squat, 1, "200");
        await WaitForRetryTimerAsync();
        bool offeredWhileRetrying = cut.FindAll(".entry-save-retry").Count > 0;

        // Act
        await UseUpRetriesAsync(alreadyWaiting: true);

        // Assert
        offeredWhileRetrying.ShouldBeFalse();
        await cut.WaitForAssertionAsync(() => cut.Find(".entry-save-retry").TextContent.ShouldBe("Reyna aftur"));
        StatusText(cut).ShouldBe("1 óvistuð");
        _writes.Sent.Count.ShouldBe(4);
    }

    [Fact]
    public async Task SavesEveryFailedValue_WhenRetryIsPressed()
    {
        // Arrange
        RegisterAdmin([MakeParticipation(1, "Jón Jónsson"), MakeParticipation(2, "Gunnar Gunnarsson")]);
        IRenderedComponent<MeetResultsEntryPage> cut = await RenderLoadedPageAsync();
        _writes.Status = HttpStatusCode.InternalServerError;
        _ = CommitAsync(cut, 1, Discipline.Squat, 1, "200");
        await UseUpRetriesAsync();
        _ = CommitAsync(cut, 2, Discipline.Squat, 1, "180");
        await UseUpRetriesAsync();
        await cut.WaitForAssertionAsync(() => StatusText(cut).ShouldBe("2 óvistaðar"));
        _writes.Status = HttpStatusCode.NoContent;
        _writes.Sent.Clear();

        // Act
        await cut.Find(".entry-save-retry").ClickAsync(new MouseEventArgs());

        // Assert
        await cut.WaitForAssertionAsync(() => StatusText(cut).ShouldBe("Allt vistað"));
        _writes.Sent.Order().ShouldBe(
        [
            "PUT /meets/1/participants/1/attempts/1/1",
            "PUT /meets/1/participants/2/attempts/1/1",
        ]);
        cut.FindAll(".entry-save-retry").ShouldBeEmpty();
        cut.FindAll(".attempt-input.is-unsaved").ShouldBeEmpty();
    }

    [Fact]
    public async Task KeepsRetryWithoutNewAutomaticRetries_WhenTheRetryFailsAgain()
    {
        // Arrange
        RegisterAdmin([MakeParticipation(1, "Jón Jónsson")]);
        IRenderedComponent<MeetResultsEntryPage> cut = await RenderLoadedPageAsync();
        _writes.Status = HttpStatusCode.InternalServerError;
        _ = CommitAsync(cut, 1, Discipline.Squat, 1, "200");
        await UseUpRetriesAsync();
        await cut.WaitForAssertionAsync(() => cut.Find(".entry-save-retry"));

        // Act
        await cut.Find(".entry-save-retry").ClickAsync(new MouseEventArgs());

        // Assert
        await Eventually.AssertAsync(() => _writes.Sent.Count.ShouldBe(5));
        await cut.WaitForAssertionAsync(() => cut.Find(".entry-save-retry").ShouldNotBeNull());
        _time.ActiveTimerCount.ShouldBe(0);
        StatusText(cut).ShouldBe("1 óvistuð");
    }

    [Fact]
    public async Task DoesNotResendValuesTheServerRejected_WhenRetryIsPressed()
    {
        // Arrange
        RegisterAdmin([MakeParticipation(1, "Jón Jónsson"), MakeParticipation(2, "Gunnar Gunnarsson")]);
        IRenderedComponent<MeetResultsEntryPage> cut = await RenderLoadedPageAsync();
        _writes.Status = HttpStatusCode.BadRequest;
        await CommitAsync(cut, 2, Discipline.Squat, 1, "180");
        _writes.Status = HttpStatusCode.InternalServerError;
        _ = CommitAsync(cut, 1, Discipline.Squat, 1, "200");
        await UseUpRetriesAsync();
        await cut.WaitForAssertionAsync(() => cut.Find(".entry-save-retry"));
        _writes.Sent.Clear();

        // Act
        await cut.Find(".entry-save-retry").ClickAsync(new MouseEventArgs());

        // Assert
        await Eventually.AssertAsync(() => _writes.Sent.ShouldBe(["PUT /meets/1/participants/1/attempts/1/1"]));
    }

    [Fact]
    public async Task HidesRetry_WhenAFailedValueNoLongerPassesTheChecks()
    {
        // Arrange
        RegisterAdmin([MakeParticipation(1, "Jón Jónsson")]);
        IRenderedComponent<MeetResultsEntryPage> cut = await RenderLoadedPageAsync();
        _writes.Status = HttpStatusCode.InternalServerError;
        _ = CommitAsync(cut, 1, Discipline.Squat, 2, "200");
        await UseUpRetriesAsync();
        await cut.WaitForAssertionAsync(() => cut.Find(".entry-save-retry"));
        _writes.Status = HttpStatusCode.NoContent;

        // Act: a first round above the second puts both out of order.
        await CommitAsync(cut, 1, Discipline.Squat, 1, "210");

        // Assert
        await cut.WaitForAssertionAsync(() => cut.FindAll(".entry-save-retry").ShouldBeEmpty());
        StatusText(cut).ShouldBe("2 óvistaðar");
    }

    [Fact]
    public async Task SendsTheWaitingRoundAfterTheFailedOne_WhenRetryIsPressed()
    {
        // Arrange
        RegisterAdmin([MakeParticipation(1, "Jón Jónsson", attempts: RaisedSquats)]);
        IRenderedComponent<MeetResultsEntryPage> cut = await RenderLoadedPageAsync();
        await CommitAsync(cut, 1, Discipline.Squat, 1, "215");
        _writes.Status = HttpStatusCode.InternalServerError;
        _ = CommitAsync(cut, 1, Discipline.Squat, 2, "220");
        await UseUpRetriesAsync();
        await cut.WaitForAssertionAsync(() => cut.Find(".entry-save-retry"));
        _writes.Status = HttpStatusCode.NoContent;
        _writes.Sent.Clear();

        // Act
        await cut.Find(".entry-save-retry").ClickAsync(new MouseEventArgs());

        // Assert
        await cut.WaitForAssertionAsync(() => StatusText(cut).ShouldBe("Allt vistað"));
        _writes.Sent.ShouldBe(
        [
            "PUT /meets/1/participants/1/attempts/1/2",
            "PUT /meets/1/participants/1/attempts/1/1",
        ]);
    }

    [Fact]
    public async Task CountsARoundWaitingForAnotherAsUnsaved()
    {
        // Arrange
        RegisterAdmin([MakeParticipation(1, "Jón Jónsson", attempts: [.. RaisedSquats, new MeetAttempt(Discipline.Squat, 3, 220m, true)])]);
        IRenderedComponent<MeetResultsEntryPage> cut = await RenderLoadedPageAsync();
        await CommitAsync(cut, 1, Discipline.Squat, 1, "215");

        // Act
        await CommitAsync(cut, 1, Discipline.Squat, 2, "225");

        // Assert
        await cut.WaitForAssertionAsync(() => StatusText(cut).ShouldBe("2 óvistaðar"));
        _writes.Sent.ShouldBeEmpty();
        cut.FindComponent<NavigationLock>().Instance.ConfirmExternalNavigation.ShouldBeTrue();
    }

    [Fact]
    public async Task AsksBeforeLeaving_WhenValuesAreUnsaved()
    {
        // Arrange
        RegisterAdmin([MakeParticipation(1, "Jón Jónsson")]);
        _context.JSInterop.Setup<bool>(ConfirmIdentifier, _ => true).SetResult(false);
        IRenderedComponent<MeetResultsEntryPage> cut = await RenderLoadedPageAsync();
        await CommitAsync(cut, 1, Discipline.Squat, 1, "abc");
        NavigationManager navigation = _context.Services.GetRequiredService<NavigationManager>();

        // Act
        navigation.NavigateTo("/meets/test-meet");

        // Assert
        await Eventually.AssertAsync(() => _context.JSInterop.VerifyInvoke(ConfirmIdentifier));
        navigation.Uri.ShouldBe("http://localhost/");
        cut.FindComponent<NavigationLock>().Instance.ConfirmExternalNavigation.ShouldBeTrue();
    }

    [Fact]
    public async Task LeavesWithoutAsking_WhenEverythingIsSaved()
    {
        // Arrange
        RegisterAdmin([MakeParticipation(1, "Jón Jónsson")]);
        IRenderedComponent<MeetResultsEntryPage> cut = await RenderLoadedPageAsync();
        await CommitAsync(cut, 1, Discipline.Squat, 1, "200");
        NavigationManager navigation = _context.Services.GetRequiredService<NavigationManager>();

        // Act
        navigation.NavigateTo("/meets/test-meet");

        // Assert
        await Eventually.AssertAsync(() => navigation.Uri.ShouldBe("http://localhost/meets/test-meet"));
        _context.JSInterop.VerifyNotInvoke(ConfirmIdentifier);
        cut.FindComponent<NavigationLock>().Instance.ConfirmExternalNavigation.ShouldBeFalse();
    }

    [Fact]
    public async Task StopsCountingALiftersValues_WhenTheLifterIsRemoved()
    {
        // Arrange
        List<MeetParticipation> participations = [MakeParticipation(1, "Jón Jónsson"), MakeParticipation(2, "Gunnar Gunnarsson")];
        RegisterAdmin(participations);
        IRenderedComponent<MeetResultsEntryPage> cut = await RenderLoadedPageAsync();
        await CommitAsync(cut, 1, Discipline.Squat, 1, "abc");
        await cut.WaitForAssertionAsync(() => StatusText(cut).ShouldBe("1 óvistuð"));
        participations.RemoveAt(0);

        // Act
        await cut.Find("[aria-label='Breyta: Jón Jónsson']").ClickAsync(new MouseEventArgs());
        await cut.Find("#edit-participant-1 .edit-dialog-remove").ClickAsync(new MouseEventArgs());
        await cut.Find("#edit-participant-1 .edit-dialog-remove").ClickAsync(new MouseEventArgs());

        // Assert
        await cut.WaitForAssertionAsync(() => cut.FindAll(".entry-row").Count.ShouldBe(1));
        StatusText(cut).ShouldBe("Allt vistað");
    }

    [Fact]
    public async Task ShowsTheSavedValueAgain_WhenTheFilterHidTheLifterWhileTheSaveWasOnItsWay()
    {
        // Arrange
        RegisterAdmin([MakeParticipation(1, "Jón Jónsson", attempts: EveryAttempt), MakeParticipation(2, "Gunnar Gunnarsson")]);
        IRenderedComponent<MeetResultsEntryPage> cut = await RenderLoadedPageAsync();
        TaskCompletionSource answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _writes.Hold = answer.Task;
        Task commit = CommitAsync(cut, 1, Discipline.Deadlift, 3, "255");
        await ToggleFilterAsync(cut);
        cut.FindAll("#attempt-1-3-3").ShouldBeEmpty();

        // Act
        answer.SetResult();
        await commit;
        await ToggleFilterAsync(cut);

        // Assert
        await cut.WaitForAssertionAsync(() => cut.Find("#attempt-1-3-3").GetAttribute("value").ShouldBe("255,0"));
    }

    [Fact]
    public async Task DoesNotCountTheHiddenLiftersValue_WhenItsSaveFailsAfterTheFilterHidTheLifter()
    {
        // Arrange
        RegisterAdmin([MakeParticipation(1, "Jón Jónsson", attempts: EveryAttempt), MakeParticipation(2, "Gunnar Gunnarsson")]);
        IRenderedComponent<MeetResultsEntryPage> cut = await RenderLoadedPageAsync();
        TaskCompletionSource answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _writes.Hold = answer.Task;
        _writes.Status = HttpStatusCode.BadRequest;
        Task commit = CommitAsync(cut, 1, Discipline.Deadlift, 3, "255");
        await ToggleFilterAsync(cut);

        // Act
        answer.SetResult();
        await commit;

        // Assert
        await cut.WaitForAssertionAsync(() => StatusText(cut).ShouldBe("Allt vistað"));
    }

    [Theory]
    [InlineData(false, "1 af 2 fullskráðir", "Með auða reiti (1)")]
    [InlineData(true, "2 af 2 fullskráðir", "Með auða reiti (0)")]
    public async Task CountsALifterWithEveryAttemptButNoPlaceAsIncomplete_OnlyWhenPlacesAreTyped(bool calculatePlaces, string count, string filter)
    {
        // Arrange
        RegisterAdmin(
            [MakeParticipation(1, "Jón Jónsson", attempts: EveryAttempt), MakeParticipation(2, "Gunnar Gunnarsson", attempts: EveryAttempt) with { Rank = 0 }],
            calculatePlaces: calculatePlaces);

        // Act
        IRenderedComponent<MeetResultsEntryPage> cut = await RenderLoadedPageAsync();

        // Assert
        cut.Find(".entry-count").TextContent.ShouldBe(count);
        cut.Find(".entry-filter-chip").TextContent.ShouldBe(filter);
    }

    [Fact]
    public async Task ShowsALifterMissingOnlyAPlace_WhenTheFilterIsOn()
    {
        // Arrange
        RegisterAdmin([MakeParticipation(1, "Jón Jónsson", attempts: EveryAttempt), MakeParticipation(2, "Gunnar Gunnarsson", attempts: EveryAttempt) with { Rank = 0 }]);
        IRenderedComponent<MeetResultsEntryPage> cut = await RenderLoadedPageAsync();

        // Act
        await ToggleFilterAsync(cut);

        // Assert
        cut.FindAll(".entry-athlete").Select(a => a.TextContent).ShouldBe(["Gunnar Gunnarsson"]);
    }

    [Fact]
    public async Task CountsALifterWhoIsOutAsCompleteWithoutAPlace_OnlyWhenEveryAttemptIsSaved()
    {
        // Arrange
        MeetAttempt[] failedSquats = [.. EveryAttempt.Select(a => a.Discipline == Discipline.Squat ? a with { IsGood = false } : a)];
        RegisterAdmin(
        [
            MakeParticipation(1, "Jón Jónsson", attempts: failedSquats) with { Rank = 0 },
            MakeParticipation(2, "Gunnar Gunnarsson", attempts: EveryAttempt) with { Rank = 0, BannedOnMeetDate = true },
            MakeParticipation(3, "Ari Arason", attempts: failedSquats.Take(8)) with { Rank = 0 },
        ]);

        // Act
        IRenderedComponent<MeetResultsEntryPage> cut = await RenderLoadedPageAsync();

        // Assert
        cut.Find(".entry-count").TextContent.ShouldBe("2 af 3 fullskráðir");
    }

    [Fact]
    public async Task CountsTheLifterAsComplete_WhenTheMissingPlaceIsSaved()
    {
        // Arrange
        RegisterAdmin([MakeParticipation(1, "Jón Jónsson", attempts: EveryAttempt) with { Rank = 0 }]);
        IRenderedComponent<MeetResultsEntryPage> cut = await RenderLoadedPageAsync();

        // Act
        await CommitPlaceAsync(cut, 1, "7");

        // Assert
        await cut.WaitForAssertionAsync(() => cut.Find(".entry-count").TextContent.ShouldBe("1 af 1 fullskráðir"));
        StatusText(cut).ShouldBe("Allt vistað");
    }

    [Fact]
    public async Task CountsAPlaceThatFailsTheCheckAsUnsavedAndAsksBeforeLeaving()
    {
        // Arrange
        RegisterAdmin([MakeParticipation(1, "Jón Jónsson")]);
        IRenderedComponent<MeetResultsEntryPage> cut = await RenderLoadedPageAsync();

        // Act
        await CommitPlaceAsync(cut, 1, "100");

        // Assert
        await cut.WaitForAssertionAsync(() => StatusText(cut).ShouldBe("1 óvistuð"));
        cut.FindComponent<NavigationLock>().Instance.ConfirmExternalNavigation.ShouldBeTrue();
        _writes.Sent.ShouldBeEmpty();
    }

    [Fact]
    public async Task ShowsSaving_WhileAPlaceIsOnItsWay()
    {
        // Arrange
        RegisterAdmin([MakeParticipation(1, "Jón Jónsson")]);
        IRenderedComponent<MeetResultsEntryPage> cut = await RenderLoadedPageAsync();
        TaskCompletionSource answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _writes.Hold = answer.Task;

        // Act
        Task commit = CommitPlaceAsync(cut, 1, "7");

        // Assert
        await cut.WaitForAssertionAsync(() => StatusText(cut).ShouldBe("Vista…"));
        answer.SetResult();
        await commit;
    }

    [Fact]
    public async Task SavesAPlaceWhoseRetriesAreUsedUp_WhenRetryIsPressed()
    {
        // Arrange
        RegisterAdmin([MakeParticipation(1, "Jón Jónsson")]);
        IRenderedComponent<MeetResultsEntryPage> cut = await RenderLoadedPageAsync();
        _writes.Status = HttpStatusCode.InternalServerError;
        _ = CommitPlaceAsync(cut, 1, "7");
        await UseUpRetriesAsync();
        await cut.WaitForAssertionAsync(() => cut.Find(".entry-save-retry"));
        _writes.Sent.Count.ShouldBe(4);
        _writes.Status = HttpStatusCode.NoContent;

        // Act
        await cut.Find(".entry-save-retry").ClickAsync(new MouseEventArgs());

        // Assert
        await cut.WaitForAssertionAsync(() => StatusText(cut).ShouldBe("Allt vistað"));
        _writes.Sent.Count.ShouldBe(5);
        _writes.Sent.ShouldAllBe(w => w == "PUT /meets/1/participants/1/place");
    }

    [Fact]
    public async Task GoesToLoginWithoutAsking_WhenTheSessionExpiresWithUnsavedValues()
    {
        // Arrange
        NavigationManager navigation = RegisterSignedInAdminWithRealSession([MakeParticipation(1, "Jón Jónsson"), MakeParticipation(2, "Gunnar Gunnarsson")]);
        _context.JSInterop.Setup<bool>(ConfirmIdentifier, _ => true).SetResult(false);
        IRenderedComponent<MeetResultsEntryPage> cut = await RenderLoadedPageAsync();
        await CommitAsync(cut, 1, Discipline.Squat, 1, "abc");
        await cut.WaitForAssertionAsync(() => StatusText(cut).ShouldBe("1 óvistuð"));
        _writes.Status = HttpStatusCode.Unauthorized;

        // Act
        await CommitAsync(cut, 2, Discipline.Squat, 1, "200");

        // Assert
        await Eventually.AssertAsync(() => navigation.Uri.ShouldStartWith("http://localhost/login?reason=session-expired"));
        _context.JSInterop.VerifyNotInvoke(ConfirmIdentifier);
    }

    [Fact]
    public void ShowsNotFoundMessage_WhenTheApiAnswers404()
    {
        // Arrange
        RegisterNotFoundHttpClient();
        _context.AddAuthorization().SetRoles("Admin");

        // Act
        IRenderedComponent<MeetResultsEntryPage> cut = _context.Render<MeetResultsEntryPage>(p => p.Add(c => c.Slug, "nonexistent"));

        // Assert
        cut.WaitForAssertion(() => cut.Find("[role='alert']").TextContent.Trim().ShouldBe("Mót fannst ekki."));
    }

    [Fact]
    public void ShowsNotFoundMessage_WhenMeetReturnsNull()
    {
        // Arrange
        RegisterNullMeetHttpClient();

        // Act
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("[role='alert']").TextContent.ShouldContain("fannst ekki");
        });
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    private static MeetParticipation MakeParticipation(
        int participationId,
        string athlete,
        string gender = "M",
        string ageCategory = "Open",
        string ageCategorySlug = "open",
        string weightCategory = "83",
        decimal bodyWeight = 82.5m,
        IEnumerable<MeetAttempt>? attempts = null) =>
        new(
            ParticipationId: participationId,
            MeetId: 1,
            Rank: participationId,
            Athlete: athlete,
            AthleteSlug: $"athlete-{participationId}",
            Gender: gender,
            YearOfBirth: 1990,
            AgeCategory: ageCategory,
            AgeCategorySlug: ageCategorySlug,
            WeightCategory: weightCategory,
            Club: string.Empty,
            ClubSlug: string.Empty,
            ClubLogoImageFilename: null,
            Country: new ParticipationCountry("ISL", "IS", "Ísland"),
            BodyWeight: bodyWeight,
            Total: 0m,
            IpfPoints: 0m,
            Disqualified: false,
            Attempts: attempts ?? [])
        {
            WeightCategoryMaxWeight = WeightClassLimit.For(weightCategory),
        };

    private static string StatusText(IRenderedComponent<MeetResultsEntryPage> cut) =>
        cut.Find(".entry-status-row [role='status']").TextContent.Trim();

    private static Task CommitAsync(IRenderedComponent<MeetResultsEntryPage> cut, int participationId, Discipline discipline, int round, string value) =>
        cut.InvokeAsync(() => cut.Find($"#attempt-{participationId}-{(int)discipline}-{round}")
            .TriggerEventAsync("onattemptcommit", new AttemptCommitEventArgs { Value = value, Good = true }));

    private static Task CommitPlaceAsync(IRenderedComponent<MeetResultsEntryPage> cut, int participationId, string value) =>
        cut.InvokeAsync(() => cut.Find($"#place-{participationId}")
            .TriggerEventAsync("onattemptcommit", new AttemptCommitEventArgs { Value = value }));

    private static Task ToggleFilterAsync(IRenderedComponent<MeetResultsEntryPage> cut) =>
        cut.FindAll("button").Single(b => b.TextContent.StartsWith("Með auða reiti", StringComparison.Ordinal)).ClickAsync(new MouseEventArgs());

    private async Task<IRenderedComponent<MeetResultsEntryPage>> RenderLoadedPageAsync()
    {
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();
        await cut.WaitForAssertionAsync(() => cut.FindAll("input.attempt-input").ShouldNotBeEmpty());
        return cut;
    }

    private Task WaitForRetryTimerAsync() =>
        Eventually.AssertAsync(() => _time.ActiveTimerCount.ShouldBe(1));

    // Lets the three automatic retries of one failing save run out; each delay is at most 4,8 seconds.
    private async Task UseUpRetriesAsync(bool alreadyWaiting = false)
    {
        for (int retry = 0; retry < 3; retry++)
        {
            if (retry > 0 || !alreadyWaiting)
            {
                await WaitForRetryTimerAsync();
            }

            _time.Advance(TimeSpan.FromSeconds(5));
        }

        await Eventually.AssertAsync(() => _time.ActiveTimerCount.ShouldBe(0));
    }

    private IRenderedComponent<MeetResultsEntryPage> RenderPage() =>
        _context.Render<MeetResultsEntryPage>(parameters => parameters.Add(p => p.Slug, "test-meet"));

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void RegisterNotFoundHttpClient() =>
        _context.Services.AddSingleton(new HttpClient(new NotFoundHttpMessageHandler()) { BaseAddress = new Uri("http://localhost") });

    private void RegisterConfiguration()
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ImageBaseUrl"] = "https://images.example.com",
            })
            .Build();
        _context.Services.AddSingleton(configuration);
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void RegisterNullMeetHttpClient()
    {
        NullMeetHandler handler = new();
        HttpClient httpClient = new(handler) { BaseAddress = new Uri("http://localhost") };
        _context.Services.AddSingleton(httpClient);
        _context.AddAuthorization().SetRoles("Admin");
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private List<string> RegisterAdmin(
        List<MeetParticipation> participations,
        bool publishedResults = true,
        bool isInternational = false,
        bool showBodyWeight = true,
        string resultMode = "Standard",
        TimeSpan responseDelay = default,
        List<AwaitingWeighInLifter>? awaitingWeighIn = null,
        MeetManagement? management = null,
        bool calculatePlaces = false)
    {
        List<string> requestedPaths = [];
        MeetDetailsPageMockHandler mock = new(participations, calculatePlaces: calculatePlaces, publishedResults: publishedResults, isInternational: isInternational, showBodyWeight: showBodyWeight, resultMode: resultMode, awaitingWeighIn: awaitingWeighIn, management: management);
        RecordingHandler handler = new(new DelayingHandler(new AttemptWriteHandler(mock, _writes), responseDelay), requestedPaths);
        HttpClient httpClient = new(handler) { BaseAddress = new Uri("http://localhost") };
        _context.Services.AddSingleton(httpClient);
        _context.Services.AddSingleton<TimeProvider>(_time);
        _context.AddAuthorization().SetRoles("Admin");
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        return requestedPaths;
    }

    // The page with the app's own session handling: a 401 signs the user out and goes to the login page.
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private NavigationManager RegisterSignedInAdminWithRealSession(List<MeetParticipation> participations)
    {
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        TokenStorageService tokenStorage = new(_context.JSInterop.JSRuntime);
        JwtAuthenticationStateProvider authStateProvider = new(tokenStorage, _time);
        authStateProvider.MarkUserAsAuthenticated(TestJwt.ExpiringAt(_time.GetUtcNow().AddMinutes(60)));
        Uri baseAddress = new("http://localhost/");
        _context.Services.AddSingleton<TimeProvider>(_time);
        _context.Services.AddSingleton<AuthenticationStateProvider>(authStateProvider);
        _context.Services.AddSingleton(services => new HttpClient(
            new AuthorizationMessageHandler(tokenStorage, authStateProvider, services.GetRequiredService<NavigationManager>(), baseAddress)
            {
                InnerHandler = new AttemptWriteHandler(new MeetDetailsPageMockHandler(participations), _writes),
            })
        {
            BaseAddress = baseAddress,
        });
        return _context.Services.GetRequiredService<NavigationManager>();
    }

    private sealed class AttemptWrites
    {
        public List<string> Sent { get; } = [];

        public HttpStatusCode Status { get; set; } = HttpStatusCode.NoContent;

        public Task? Hold { get; set; }
    }

    // Answers attempt and place saves and deletes as told; everything else goes to the meet page mock.
    private sealed class AttemptWriteHandler(HttpMessageHandler inner, AttemptWrites writes) : DelegatingHandler(inner)
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string path = request.RequestUri?.AbsolutePath ?? string.Empty;
            bool isField = path.Contains("/attempts/", StringComparison.Ordinal) || path.EndsWith("/place", StringComparison.Ordinal);

            // A saved row reloads its own lifter; it keeps what it shows when the reload fails.
            if (request.Method == HttpMethod.Get && path.Contains("/participations/", StringComparison.Ordinal))
            {
                return new HttpResponseMessage(HttpStatusCode.NotFound);
            }

            if (request.Method == HttpMethod.Delete && !isField)
            {
                return new HttpResponseMessage(HttpStatusCode.NoContent);
            }

            if (request.Method == HttpMethod.Get || !isField)
            {
                return await base.SendAsync(request, cancellationToken);
            }

            writes.Sent.Add($"{request.Method} {path}");

            if (writes.Hold is { } hold)
            {
                writes.Hold = null;
                await hold.WaitAsync(cancellationToken);
            }

            return new HttpResponseMessage(writes.Status);
        }
    }

    private sealed class RecordingHandler(HttpMessageHandler inner, List<string> paths) : DelegatingHandler(inner)
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            paths.Add(request.RequestUri?.AbsolutePath ?? string.Empty);
            return base.SendAsync(request, cancellationToken);
        }
    }

    // A real API answers after the page's first render; the mock answers at once unless delayed.
    private sealed class DelayingHandler(HttpMessageHandler inner, TimeSpan delay) : DelegatingHandler(inner)
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (delay > TimeSpan.Zero)
            {
                await Task.Delay(delay, cancellationToken);
            }

            return await base.SendAsync(request, cancellationToken);
        }
    }

    private sealed class NullMeetHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("null", System.Text.Encoding.UTF8, "application/json"),
            });
        }
    }
}
