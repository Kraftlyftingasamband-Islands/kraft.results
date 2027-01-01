using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;

using Bunit;
using Bunit.TestDoubles;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Clubs;
using KRAFT.Results.Contracts.Users;
using KRAFT.Results.Web.Client.Features.Users;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Users;

public sealed class EditUserPageTests : IDisposable
{
    private const int ArmannId = 1;
    private const int StjarnanId = 2;

    private readonly BunitContext _context = new();
    private readonly List<ChangeUserRoleCommand> _roleChanges = [];
    private readonly List<ChangeClubAdminCommand> _clubAdminChanges = [];
    private readonly List<string> _deleteUris = [];
    private readonly List<string> _linkRequests = [];

    [Fact]
    public void ShowsLoadingSpinner_WhenDataIsBeingFetched()
    {
        // Arrange
        RegisterHttpClient(delay: true);

        // Act
        IRenderedComponent<EditUserPage> cut = _context.Render<EditUserPage>(
            p => p.Add(c => c.UserId, 1));

        // Assert
        cut.Find("[role='status']").ShouldNotBeNull();
        cut.Find(".visually-hidden").TextContent.ShouldBe("Sæki gögn...");
    }

    [Fact]
    public void ShowsNotFoundMessage_WhenTheApiAnswers404()
    {
        // Arrange
        RegisterNotFoundHttpClient();
        _context.AddAuthorization();

        // Act
        IRenderedComponent<EditUserPage> cut = _context.Render<EditUserPage>(p => p.Add(c => c.UserId, 99));

        // Assert
        cut.WaitForAssertion(() => cut.Find("[role='alert']").TextContent.Trim().ShouldBe("Notandi fannst ekki."));
    }

    [Fact]
    public void ShowsNotFoundMessage_WhenUserReturnsNull()
    {
        // Arrange
        RegisterNullUserHttpClient();

        // Act
        IRenderedComponent<EditUserPage> cut = _context.Render<EditUserPage>(
            p => p.Add(c => c.UserId, 99));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("[role='alert']").ShouldNotBeNull();
            cut.Find("[role='alert']").TextContent.ShouldContain("fannst ekki");
        });
    }

    [Fact]
    public void ShowsErrorWithRetryButton_WhenHttpRequestFails()
    {
        // Arrange
        RegisterFailingHttpClient();

        // Act
        IRenderedComponent<EditUserPage> cut = _context.Render<EditUserPage>(
            p => p.Add(c => c.UserId, 1));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("[role='alert']").ShouldNotBeNull();
            cut.Find(".retry-btn").ShouldNotBeNull();
        });
    }

    [Fact]
    public void ShowsUserForm_WhenLoaded()
    {
        // Arrange
        RegisterHttpClient();

        // Act
        IRenderedComponent<EditUserPage> cut = _context.Render<EditUserPage>(
            p => p.Add(c => c.UserId, 1));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("form").ShouldNotBeNull();
        });
    }

    [Fact]
    public void DisablesRoleSwitches_WhenEditingSelf()
    {
        // Arrange
        RegisterHttpClient(currentUserId: 1);

        // Act
        IRenderedComponent<EditUserPage> cut = _context.Render<EditUserPage>(
            p => p.Add(c => c.UserId, 1));

        // Assert
        cut.WaitForAssertion(() =>
        {
            IReadOnlyList<AngleSharp.Dom.IElement> roleCheckboxes = cut.FindAll("button[role='switch']");
            roleCheckboxes.Count.ShouldBeGreaterThan(0);
            bool allDisabled = roleCheckboxes.All(cb => cb.GetAttribute("disabled") != null);
            allDisabled.ShouldBeTrue();
        });
    }

    [Fact]
    public void EnablesRoleSwitches_WhenEditingAnotherUser()
    {
        // Arrange
        RegisterHttpClient(currentUserId: 2);

        // Act
        IRenderedComponent<EditUserPage> cut = _context.Render<EditUserPage>(
            p => p.Add(c => c.UserId, 1));

        // Assert
        cut.WaitForAssertion(() =>
        {
            IReadOnlyList<AngleSharp.Dom.IElement> roleCheckboxes = cut.FindAll("button[role='switch']");
            roleCheckboxes.Count.ShouldBeGreaterThan(0);
            bool allEnabled = roleCheckboxes.All(cb => cb.GetAttribute("disabled") is null);
            allEnabled.ShouldBeTrue();
        });
    }

    [Fact]
    public void FillsFormFieldsFromKeptData_WithoutSpinner()
    {
        // Arrange
        RegisterHttpClient();
        BunitPersistentComponentState state = _context.AddPersistentState();
        IRenderedComponent<EditUserPage> prerendered = _context.Render<EditUserPage>(
            p => p.Add(c => c.UserId, 1));
        prerendered.WaitForAssertion(() => prerendered.Find("form"));
        state.TriggerOnPersisting();

        // Act
        IRenderedComponent<EditUserPage> cut = _context.Render<EditUserPage>(
            p => p.Add(c => c.UserId, 1));

        // Assert
        cut.FindAll(".visually-hidden").Count.ShouldBe(0);
        cut.Find("#firstname").GetAttribute("value").ShouldBe("Jon");
        cut.Find("#email").GetAttribute("value").ShouldBe("jon@example.com");
        cut.Find("#role-admin").GetAttribute("aria-checked").ShouldBe("true");
    }

    [Fact]
    public void ShowsAdminThenMeetOperatorSwitch_WithTheirLabelsAndHints()
    {
        // Arrange
        RegisterHttpClient();

        // Act
        IRenderedComponent<EditUserPage> cut = _context.Render<EditUserPage>(
            p => p.Add(c => c.UserId, 1));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.FindAll("button[role='switch']").Select(s => s.Id).ToList().ShouldBe(["role-admin", "role-meetoperator"]);
            cut.FindAll(".toggle-label").Select(l => l.TextContent.Trim()).ToList().ShouldBe(["Stjórnandi", "Mótsstjóri"]);
            cut.Find("#role-admin").GetAttribute("aria-label").ShouldBe("Stjórnandi");
            cut.Find("#role-meetoperator").GetAttribute("aria-label").ShouldBe("Mótsstjóri");
            cut.FindAll(".toggle-hint").Select(h => h.TextContent.Trim()).ToList().ShouldBe(
            [
                "Getur breytt öllu, líka notendum og félögum",
                "Getur undirbúið og keyrt mót þar til þeim lýkur",
            ]);
        });
    }

    [Fact]
    public void SavesMeetOperatorBesideAdmin_WhenMeetOperatorSwitchTurnedOn()
    {
        // Arrange
        RegisterHttpClient(currentUserId: 2);
        IRenderedComponent<EditUserPage> cut = RenderLoaded();
        NavigationManager navigation = _context.Services.GetRequiredService<NavigationManager>();
        cut.Find("#role-meetoperator").Click();

        // Act
        cut.Find("form").Submit();

        // Assert
        Eventually.Assert(() => navigation.Uri.ShouldBe("http://localhost/users"));
        _roleChanges.ShouldHaveSingleItem().Roles.Order().ShouldBe(["Admin", "MeetOperator"]);
    }

    [Fact]
    public void SavesWithNoRole_WhenAdminSwitchTurnedOff()
    {
        // Arrange
        RegisterHttpClient(currentUserId: 2);
        IRenderedComponent<EditUserPage> cut = RenderLoaded();
        NavigationManager navigation = _context.Services.GetRequiredService<NavigationManager>();
        cut.Find("#role-admin").Click();

        // Act
        cut.Find("form").Submit();

        // Assert
        Eventually.Assert(() => navigation.Uri.ShouldBe("http://localhost/users"));
        _roleChanges.ShouldHaveSingleItem().Roles.ShouldBeEmpty();
        cut.FindAll("#roles-error").ShouldBeEmpty();
    }

    [Fact]
    public void ShowsDeleteInDangerZone_WithConfirmDialog()
    {
        // Arrange
        RegisterHttpClient();

        // Act
        IRenderedComponent<EditUserPage> cut = _context.Render<EditUserPage>(
            p => p.Add(c => c.UserId, 1));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find(".form-panel-danger .form-panel-title").TextContent.ShouldBe("Hættusvæði");
            cut.Find("#delete-user-dialog-message").TextContent.ShouldBe("Ertu viss um að þú viljir eyða notandanum \"Jon Jonsson\"?");
        });
    }

    [Fact]
    public void ShowsCancelThenSave_InSaveBar()
    {
        // Arrange
        RegisterHttpClient();

        // Act
        IRenderedComponent<EditUserPage> cut = _context.Render<EditUserPage>(
            p => p.Add(c => c.UserId, 1));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find(".save-bar-cancel").TextContent.Trim().ShouldBe("Hætta við");
            cut.Find(".save-bar button[type='submit']").TextContent.Trim().ShouldBe("Vista");
        });
    }

    [Fact]
    public void ShowsUnsavedChanges_WhenFieldEdited()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<EditUserPage> cut = _context.Render<EditUserPage>(
            p => p.Add(c => c.UserId, 1));
        cut.WaitForAssertion(() => cut.Find("#firstname"));
        cut.Find(".save-bar-status").TextContent.Trim().ShouldBeEmpty();

        // Act
        cut.Find("#firstname").Change("Nyr");

        // Assert
        cut.Find(".save-bar-status").TextContent.ShouldContain("Óvistaðar breytingar");
    }

    [Theory]
    [InlineData(HttpStatusCode.Conflict, "Þú getur ekki eytt þínum eigin aðgangi.")]
    [InlineData(HttpStatusCode.NotFound, "Notandi fannst ekki.")]
    [InlineData(HttpStatusCode.InternalServerError, "Villa kom upp. Reyndu aftur síðar.")]
    public void ShowsErrorInDialogAndStays_WhenDeleteFails(HttpStatusCode status, string expectedError)
    {
        // Arrange
        RegisterHttpClient(onDelete: _ => new HttpResponseMessage(status));
        IRenderedComponent<EditUserPage> cut = RenderLoaded();
        NavigationManager navigation = _context.Services.GetRequiredService<NavigationManager>();

        // Act
        cut.Find("#delete-user-button").Click();
        cut.Find("#delete-user-dialog .btn-confirm").Click();

        // Assert
        cut.WaitForAssertion(() => cut.Find("#delete-user-dialog .confirm-dialog-error").TextContent.ShouldBe(expectedError));
        navigation.Uri.ShouldBe("http://localhost/");
    }

    [Fact]
    public void ShowsErrorInDialogAndStays_WhenDeleteRequestThrows()
    {
        // Arrange
        RegisterHttpClient(onDelete: _ => throw new HttpRequestException("Server error"));
        IRenderedComponent<EditUserPage> cut = RenderLoaded();
        NavigationManager navigation = _context.Services.GetRequiredService<NavigationManager>();

        // Act
        cut.Find("#delete-user-dialog .btn-confirm").Click();

        // Assert
        cut.WaitForAssertion(() => cut.Find("#delete-user-dialog .confirm-dialog-error").TextContent.ShouldBe("Villa kom upp. Reyndu aftur síðar."));
        navigation.Uri.ShouldBe("http://localhost/");
    }

    [Fact]
    public void ClearsDeleteError_WhenDialogIsOpenedAgain()
    {
        // Arrange
        RegisterHttpClient(onDelete: _ => new HttpResponseMessage(HttpStatusCode.InternalServerError));
        IRenderedComponent<EditUserPage> cut = RenderLoaded();
        cut.Find("#delete-user-dialog .btn-confirm").Click();
        cut.WaitForAssertion(() => cut.Find("#delete-user-dialog .confirm-dialog-error"));

        // Act
        cut.Find("#delete-user-button").Click();

        // Assert
        cut.FindAll("#delete-user-dialog .confirm-dialog-error").ShouldBeEmpty();
    }

    [Fact]
    public void LeavesWithoutAsking_AfterDeleteWithUnsavedChanges()
    {
        // Arrange
        RegisterHttpClient(onDelete: _ => new HttpResponseMessage(HttpStatusCode.NoContent));
        IRenderedComponent<EditUserPage> cut = RenderLoaded();
        cut.Find("#firstname").Change("Nyr");
        NavigationManager navigation = _context.Services.GetRequiredService<NavigationManager>();

        // Act
        cut.Find("#delete-user-dialog .btn-confirm").Click();

        // Assert
        Eventually.Assert(() => navigation.Uri.ShouldBe("http://localhost/users"));
        _context.JSInterop.VerifyNotInvoke("confirm");
    }

    [Fact]
    public void ShowsClubAdminPicker_WithNoClubAndEveryIcelandicClub()
    {
        // Arrange
        RegisterHttpClient();

        // Act
        IRenderedComponent<EditUserPage> cut = RenderLoaded();

        // Assert
        cut.Find("label[for='club-admin']").TextContent.Trim().ShouldBe("Stjórnandi félags");
        cut.FindAll("#club-admin option").Select(o => o.TextContent.Trim()).ToList()
            .ShouldBe(["Ekkert félag", "Ármann", "Stjarnan"]);
        cut.Find("#club-admin-hint").TextContent.Trim().ShouldBe("Ekki tengdur keppanda. Má velja hvaða íslenska félag sem er.");
    }

    [Fact]
    public void OffersOnlyTheAthletesClub_WhenUserIsLinkedToAnAthlete()
    {
        // Arrange
        RegisterHttpClient(linked: new LinkedAthlete("Anna Prófdóttir", StjarnanId, null));

        // Act
        IRenderedComponent<EditUserPage> cut = RenderLoaded();

        // Assert
        cut.FindAll("#club-admin option").Select(o => o.TextContent.Trim()).ToList()
            .ShouldBe(["Ekkert félag", "Stjarnan"]);
        cut.Find("#club-admin").HasAttribute("disabled").ShouldBeFalse();
        cut.Find("#club-admin-hint").TextContent.Trim()
            .ShouldBe("Tengdur keppandanum Anna Prófdóttir. Getur aðeins verið stjórnandi í félagi keppandans.");
    }

    [Fact]
    public void DisablesPickerAndSaysWhen_WhenLinkedAthleteSwitchesClubLater()
    {
        // Arrange
        RegisterHttpClient(linked: new LinkedAthlete("Anna Prófdóttir", null, new DateOnly(2027, 3, 1)));

        // Act
        IRenderedComponent<EditUserPage> cut = RenderLoaded();

        // Assert
        cut.FindAll("#club-admin option").Select(o => o.TextContent.Trim()).ToList().ShouldBe(["Ekkert félag"]);
        cut.Find("#club-admin").HasAttribute("disabled").ShouldBeTrue();
        cut.Find("#club-admin-hint").TextContent.Trim()
            .ShouldBe("Keppandinn skiptir um félag 01.03.2027. Getur orðið stjórnandi eftir það.");
    }

    [Fact]
    public void DisablesPickerAndSaysWhy_WhenLinkedAthleteHasNoClub()
    {
        // Arrange
        RegisterHttpClient(linked: new LinkedAthlete("Anna Prófdóttir", null, null));

        // Act
        IRenderedComponent<EditUserPage> cut = RenderLoaded();

        // Assert
        cut.FindAll("#club-admin option").Select(o => o.TextContent.Trim()).ToList().ShouldBe(["Ekkert félag"]);
        cut.Find("#club-admin").HasAttribute("disabled").ShouldBeTrue();
        cut.Find("#club-admin-hint").TextContent.Trim()
            .ShouldBe("Keppandinn Anna Prófdóttir er ekki í félagi. Getur ekki verið stjórnandi félags.");
    }

    [Fact]
    public void KeepsActiveClubAndNoClub_WhenLinkedAthleteNoLongerStaysInIt()
    {
        // Arrange
        RegisterHttpClient(clubAdminClubId: StjarnanId, linked: new LinkedAthlete("Anna Prófdóttir", null, new DateOnly(2027, 3, 1)));

        // Act
        IRenderedComponent<EditUserPage> cut = RenderLoaded();

        // Assert
        cut.FindAll("#club-admin option").Select(o => o.TextContent.Trim()).ToList().ShouldBe(["Ekkert félag", "Stjarnan"]);
        cut.Find("#club-admin").HasAttribute("disabled").ShouldBeFalse();
        cut.Find("#club-admin").GetAttribute("value").ShouldBe("2");
    }

    [Fact]
    public void SaysWhy_WhenApiRefusesTheClubForTheLinkedAthlete()
    {
        // Arrange
        RegisterHttpClient(
            currentUserId: 2,
            linked: new LinkedAthlete("Anna Prófdóttir", StjarnanId, null),
            onClubAdmin: _ => new HttpResponseMessage(HttpStatusCode.Conflict)
            {
                Content = JsonContent.Create(new ErrorResponse(ErrorCodes.ClubAdminsAthleteNotInClub, "error")),
            });
        IRenderedComponent<EditUserPage> cut = RenderLoaded();
        cut.Find("#club-admin").Change("2");

        // Act
        cut.Find("form").Submit();

        // Assert
        cut.WaitForAssertion(() => cut.Find("#edit-error").TextContent
            .ShouldContain("Keppandinn er ekki lengur í þessu félagi. Getur aðeins verið stjórnandi í félagi keppandans."));
    }

    [Fact]
    public void SelectsNoClub_WhenUserIsNotClubAdmin()
    {
        // Arrange
        RegisterHttpClient();

        // Act
        IRenderedComponent<EditUserPage> cut = RenderLoaded();

        // Assert
        cut.Find("#club-admin").GetAttribute("value").ShouldBeNullOrEmpty();
    }

    [Fact]
    public void SelectsActiveClub_WhenUserIsClubAdmin()
    {
        // Arrange
        RegisterHttpClient(clubAdminClubId: StjarnanId);

        // Act
        IRenderedComponent<EditUserPage> cut = RenderLoaded();

        // Assert
        cut.Find("#club-admin").GetAttribute("value").ShouldBe("2");
    }

    [Fact]
    public void KeepsClubAdminPickerEnabled_WhenEditingSelf()
    {
        // Arrange
        RegisterHttpClient(currentUserId: 1);

        // Act
        IRenderedComponent<EditUserPage> cut = RenderLoaded();

        // Assert
        cut.Find("#club-admin").HasAttribute("disabled").ShouldBeFalse();
    }

    [Fact]
    public void ShowsUnsavedChanges_WhenClubAdminPickerChanged()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<EditUserPage> cut = RenderLoaded();

        // Act
        cut.Find("#club-admin").Change("1");

        // Assert
        cut.Find(".save-bar-status").TextContent.ShouldContain("Óvistaðar breytingar");
    }

    [Fact]
    public void ChangesNoClubAdmin_WhenSavedWithoutTouchingPicker()
    {
        // Arrange
        RegisterHttpClient(currentUserId: 2, clubAdminClubId: StjarnanId);
        IRenderedComponent<EditUserPage> cut = RenderLoaded();
        NavigationManager navigation = _context.Services.GetRequiredService<NavigationManager>();
        cut.Find("#firstname").Change("Nyr");

        // Act
        cut.Find("form").Submit();

        // Assert
        Eventually.Assert(() => navigation.Uri.ShouldBe("http://localhost/users"));
        _clubAdminChanges.ShouldBeEmpty();
    }

    [Fact]
    public void AppointsChosenClub_WhenSaved()
    {
        // Arrange
        RegisterHttpClient(currentUserId: 2);
        IRenderedComponent<EditUserPage> cut = RenderLoaded();
        NavigationManager navigation = _context.Services.GetRequiredService<NavigationManager>();
        cut.Find("#club-admin").Change("1");

        // Act
        cut.Find("form").Submit();

        // Assert
        Eventually.Assert(() => navigation.Uri.ShouldBe("http://localhost/users"));
        _clubAdminChanges.ShouldHaveSingleItem().ShouldBe(new ChangeClubAdminCommand(ArmannId, Confirmed: false));
    }

    [Fact]
    public void AppointsClub_WhenAdminEditsSelf()
    {
        // Arrange
        RegisterHttpClient(currentUserId: 1);
        IRenderedComponent<EditUserPage> cut = RenderLoaded();
        NavigationManager navigation = _context.Services.GetRequiredService<NavigationManager>();
        cut.Find("#club-admin").Change("1");

        // Act
        cut.Find("form").Submit();

        // Assert
        Eventually.Assert(() => navigation.Uri.ShouldBe("http://localhost/users"));
        _clubAdminChanges.ShouldHaveSingleItem().ClubId.ShouldBe(ArmannId);
    }

    [Fact]
    public void SendsNoRoleChange_WhenAdminEditsSelf()
    {
        // Arrange
        RegisterHttpClient(currentUserId: 1);
        IRenderedComponent<EditUserPage> cut = RenderLoaded();
        NavigationManager navigation = _context.Services.GetRequiredService<NavigationManager>();
        cut.Find("#firstname").Change("Nyr");

        // Act
        cut.Find("form").Submit();

        // Assert
        Eventually.Assert(() => navigation.Uri.ShouldBe("http://localhost/users"));
        _roleChanges.ShouldBeEmpty();
    }

    [Fact]
    public void KeepsSavedFieldsSaved_WhenLastClubAdminWarningCancelled()
    {
        // Arrange
        RegisterHttpClient(currentUserId: 2, clubAdminClubId: StjarnanId, onClubAdmin: LastAdminUnlessConfirmed);
        IRenderedComponent<EditUserPage> cut = RenderLoaded();
        cut.Find("#firstname").Change("Nyr");
        cut.Find("#club-admin").Change(string.Empty);
        cut.Find("form").Submit();
        Eventually.Assert(() => _context.JSInterop.VerifyInvoke("Kraftresults.showDialog").Arguments.ShouldContain("last-club-admin-dialog"));

        // Act
        cut.Find("#club-admin").Change(StjarnanId.ToString(System.Globalization.CultureInfo.InvariantCulture));

        // Assert
        cut.Find(".save-bar-status").TextContent.ShouldNotContain("Óvistaðar breytingar");
    }

    [Fact]
    public void WarnsClubWillHaveNoAdmin_WhenRemovingLastClubAdmin()
    {
        // Arrange
        RegisterHttpClient(currentUserId: 2, clubAdminClubId: StjarnanId, onClubAdmin: LastAdminUnlessConfirmed);
        IRenderedComponent<EditUserPage> cut = RenderLoaded();
        NavigationManager navigation = _context.Services.GetRequiredService<NavigationManager>();
        cut.Find("#club-admin").Change(string.Empty);

        // Act
        cut.Find("form").Submit();

        // Assert
        Eventually.Assert(() => _context.JSInterop.VerifyInvoke("Kraftresults.showDialog").Arguments.ShouldContain("last-club-admin-dialog"));
        cut.Find("#last-club-admin-dialog-title").TextContent.ShouldBe("Félagið verður án stjórnanda");
        cut.Find("#last-club-admin-dialog-message").TextContent
            .ShouldBe("Jon Jonsson er eini stjórnandi félagsins Stjarnan. Enginn getur þá skráð keppendur félagsins nema KRAFT.");
        cut.Find("#last-club-admin-dialog .btn-confirm").TextContent.Trim().ShouldBe("Fjarlægja samt");
        cut.Find("#last-club-admin-dialog .btn-cancel").TextContent.Trim().ShouldBe("Hætta við");
        navigation.Uri.ShouldBe("http://localhost/");
    }

    [Fact]
    public void SavesConfirmedRemoval_AfterFjarlaegjaSamt()
    {
        // Arrange
        RegisterHttpClient(currentUserId: 2, clubAdminClubId: StjarnanId, onClubAdmin: LastAdminUnlessConfirmed);
        IRenderedComponent<EditUserPage> cut = RenderLoaded();
        NavigationManager navigation = _context.Services.GetRequiredService<NavigationManager>();
        cut.Find("#club-admin").Change(string.Empty);
        cut.Find("form").Submit();
        Eventually.Assert(() => _clubAdminChanges.Count.ShouldBe(1));
        Eventually.Assert(() => _context.JSInterop.VerifyInvoke("Kraftresults.showDialog").Arguments.ShouldContain("last-club-admin-dialog"));

        // Act
        cut.Find("#last-club-admin-dialog .btn-confirm").Click();

        // Assert
        Eventually.Assert(() => navigation.Uri.ShouldBe("http://localhost/users"));
        _clubAdminChanges.ShouldBe([new ChangeClubAdminCommand(null, false), new ChangeClubAdminCommand(null, true)]);
    }

    [Fact]
    public void ShowsError_WhenClubAdminSaveFails()
    {
        // Arrange
        RegisterHttpClient(currentUserId: 2, onClubAdmin: _ => new HttpResponseMessage(HttpStatusCode.BadRequest));
        IRenderedComponent<EditUserPage> cut = RenderLoaded();
        NavigationManager navigation = _context.Services.GetRequiredService<NavigationManager>();
        cut.Find("#club-admin").Change("1");

        // Act
        cut.Find("form").Submit();

        // Assert
        cut.WaitForAssertion(() => cut.Find("#edit-error").TextContent.ShouldContain("Villa kom upp við að breyta stjórnanda félags."));
        navigation.Uri.ShouldBe("http://localhost/");
    }

    [Fact]
    public void WarnsClubWillHaveNoAdmin_WhenDeletingLastClubAdmin()
    {
        // Arrange
        RegisterHttpClient(clubAdminClubId: StjarnanId, onDelete: LastAdminDeleteUnlessConfirmed);
        IRenderedComponent<EditUserPage> cut = RenderLoaded();
        NavigationManager navigation = _context.Services.GetRequiredService<NavigationManager>();

        // Act
        cut.Find("#delete-user-dialog .btn-confirm").Click();

        // Assert
        Eventually.Assert(() => _context.JSInterop.VerifyInvoke("Kraftresults.showDialog").Arguments.ShouldContain("last-club-admin-dialog"));
        cut.Find("#last-club-admin-dialog-message").TextContent.ShouldStartWith("Jon Jonsson er eini stjórnandi félagsins Stjarnan.");
        cut.FindAll("#delete-user-dialog .confirm-dialog-error").ShouldBeEmpty();
        navigation.Uri.ShouldBe("http://localhost/");
    }

    [Fact]
    public void DeletesConfirmed_AfterFjarlaegjaSamt()
    {
        // Arrange
        RegisterHttpClient(clubAdminClubId: StjarnanId, onDelete: LastAdminDeleteUnlessConfirmed);
        IRenderedComponent<EditUserPage> cut = RenderLoaded();
        NavigationManager navigation = _context.Services.GetRequiredService<NavigationManager>();
        cut.Find("#delete-user-dialog .btn-confirm").Click();
        Eventually.Assert(() => _deleteUris.Count.ShouldBe(1));
        Eventually.Assert(() => _context.JSInterop.VerifyInvoke("Kraftresults.showDialog").Arguments.ShouldContain("last-club-admin-dialog"));

        // Act
        cut.Find("#last-club-admin-dialog .btn-confirm").Click();

        // Assert
        Eventually.Assert(() => navigation.Uri.ShouldBe("http://localhost/users"));
        _deleteUris.ShouldBe(["/users/1", "/users/1?confirmed=true"]);
    }

    [Fact]
    public void ShowsPasswordPanelBetweenTheFormAndTheDangerZone()
    {
        // Arrange
        RegisterHttpClient();

        // Act
        IRenderedComponent<EditUserPage> cut = _context.Render<EditUserPage>(p => p.Add(c => c.UserId, 1));

        // Assert
        cut.WaitForAssertion(() => cut.Find("#password-reset-panel"));
        AngleSharp.Dom.IElement panel = cut.Find("#password-reset-panel");
        panel.PreviousElementSibling!.TagName.ShouldBe("FORM");
        panel.NextElementSibling!.ClassList.ShouldContain("form-panel-danger");
        panel.QuerySelector(".form-panel-title")!.TextContent.ShouldBe("Lykilorð");
        panel.QuerySelector("p")!.TextContent.ShouldBe("Búðu til hlekk ef notandinn hefur gleymt lykilorðinu. Hann virkar einu sinni og í 24 klst.");
        panel.QuerySelector("button")!.TextContent.Trim().ShouldBe("Búa til hlekk");
    }

    [Fact]
    public void ShowsTheLinkOnceWithCopyAndExpiry_AfterCreatingIt()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<EditUserPage> cut = _context.Render<EditUserPage>(p => p.Add(c => c.UserId, 1));
        cut.WaitForAssertion(() => cut.Find("#create-reset-link-button"));

        // Act
        cut.Find("#create-reset-link-button").Click();

        // Assert
        cut.WaitForAssertion(() => cut.Find("#reset-link"));
        _linkRequests.ShouldBe(["/users/1/password-reset-link"]);
        AngleSharp.Dom.IElement panel = cut.Find("#password-reset-panel");
        panel.QuerySelector("p")!.TextContent.ShouldBe("Sendu notandanum hlekkinn. Hann birtist aðeins núna.");
        AngleSharp.Dom.IElement link = cut.Find("#reset-link");
        link.GetAttribute("value").ShouldBe("http://localhost/reset-password/q7Vt2mXc9Lk4Rz8N");
        link.HasAttribute("readonly").ShouldBeTrue();
        link.GetAttribute("aria-label").ShouldBe("Hlekkur");
        panel.QuerySelector("button.claim-btn--primary")!.TextContent.Trim().ShouldBe("Afrita");
        panel.QuerySelector(".reset-link-note")!.TextContent.ShouldBe("Gildir til 27.12.2026 kl. 14:05. Eldri hlekkir virka ekki lengur.");
        cut.FindAll("#create-reset-link-button").ShouldBeEmpty();
    }

    [Fact]
    public void CopiesTheLinkToTheClipboard()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<EditUserPage> cut = _context.Render<EditUserPage>(p => p.Add(c => c.UserId, 1));
        cut.WaitForAssertion(() => cut.Find("#create-reset-link-button"));
        cut.Find("#create-reset-link-button").Click();
        cut.WaitForAssertion(() => cut.Find("#copy-reset-link-button"));

        // Act
        cut.Find("#copy-reset-link-button").Click();

        // Assert
        JSRuntimeInvocation invocation = _context.JSInterop.VerifyInvoke("navigator.clipboard.writeText");
        invocation.Arguments.ShouldBe(["http://localhost/reset-password/q7Vt2mXc9Lk4Rz8N"]);
    }

    [Fact]
    public void ShowsAnError_WhenCreatingTheLinkFails()
    {
        // Arrange
        RegisterHttpClient(onCreateLink: () => new HttpResponseMessage(HttpStatusCode.NotFound));
        IRenderedComponent<EditUserPage> cut = _context.Render<EditUserPage>(p => p.Add(c => c.UserId, 1));
        cut.WaitForAssertion(() => cut.Find("#create-reset-link-button"));

        // Act
        cut.Find("#create-reset-link-button").Click();

        // Assert
        cut.WaitForAssertion(() => cut.Find("#reset-link-error").TextContent.Trim().ShouldBe("Notandi fannst ekki."));
        cut.FindAll("#reset-link").ShouldBeEmpty();
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    private static HttpResponseMessage LastAdminConflict() => new(HttpStatusCode.Conflict)
    {
        Content = JsonContent.Create(new ErrorResponse(ErrorCodes.ClubAdminsLastClubAdmin, "Last club admin.")),
    };

    private static HttpResponseMessage LastAdminUnlessConfirmed(ChangeClubAdminCommand command) =>
        command.Confirmed ? new HttpResponseMessage(HttpStatusCode.OK) : LastAdminConflict();

    private static HttpResponseMessage LastAdminDeleteUnlessConfirmed(HttpRequestMessage request) =>
        request.RequestUri!.Query.Contains("confirmed=true", StringComparison.Ordinal)
            ? new HttpResponseMessage(HttpStatusCode.NoContent)
            : LastAdminConflict();

    private IRenderedComponent<EditUserPage> RenderLoaded()
    {
        IRenderedComponent<EditUserPage> cut = _context.Render<EditUserPage>(
            p => p.Add(c => c.UserId, 1));
        cut.WaitForAssertion(() => cut.Find("#delete-user-button"));
        return cut;
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void RegisterNotFoundHttpClient() =>
        _context.Services.AddSingleton(new HttpClient(new NotFoundHttpMessageHandler()) { BaseAddress = new Uri("http://localhost") });

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void RegisterHttpClient(
        bool delay = false,
        int currentUserId = 99,
        int? clubAdminClubId = null,
        Func<HttpRequestMessage, HttpResponseMessage>? onDelete = null,
        Func<ChangeClubAdminCommand, HttpResponseMessage>? onClubAdmin = null,
        LinkedAthlete? linked = null,
        Func<HttpResponseMessage>? onCreateLink = null)
    {
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        UserEditDetails user = new(
            FirstName: "Jon",
            LastName: "Jonsson",
            Email: "jon@example.com",
            Roles: ["Admin"],
            ClubAdminClubId: clubAdminClubId,
            IcelandicClubs: [new ClubOption(ArmannId, "Ármann"), new ClubOption(StjarnanId, "Stjarnan")],
            LinkedAthleteName: linked?.Name,
            LinkedAthleteClubId: linked?.ClubId,
            LinkedAthleteNextSwitch: linked?.NextSwitch);
        EditUserPageMockHandler handler = new(_roleChanges, _clubAdminChanges, _deleteUris, _linkRequests, currentUserId, user, delay, onDelete, onClubAdmin, onCreateLink);
        HttpClient httpClient = new(handler) { BaseAddress = new Uri("http://localhost") };
        _context.Services.AddSingleton(httpClient);
        BunitAuthorizationContext authContext = _context.AddAuthorization();
        authContext.SetAuthorized("test-user");
        authContext.SetClaims(new Claim(ClaimTypes.NameIdentifier, currentUserId.ToString(System.Globalization.CultureInfo.InvariantCulture)));
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void RegisterNullUserHttpClient()
    {
        NullUserHttpMessageHandler handler = new();
        HttpClient httpClient = new(handler) { BaseAddress = new Uri("http://localhost") };
        _context.Services.AddSingleton(httpClient);
        _context.AddAuthorization();
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void RegisterFailingHttpClient()
    {
        FailingHttpMessageHandler handler = new();
        HttpClient httpClient = new(handler) { BaseAddress = new Uri("http://localhost") };
        _context.Services.AddSingleton(httpClient);
        _context.AddAuthorization();
    }

    private sealed class EditUserPageMockHandler(
        List<ChangeUserRoleCommand> roleChanges,
        List<ChangeClubAdminCommand> clubAdminChanges,
        List<string> deleteUris,
        List<string> linkRequests,
        int currentUserId,
        UserEditDetails user,
        bool delay,
        Func<HttpRequestMessage, HttpResponseMessage>? onDelete,
        Func<ChangeClubAdminCommand, HttpResponseMessage>? onClubAdmin,
        Func<HttpResponseMessage>? onCreateLink) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (delay)
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }

            if (request.Method == HttpMethod.Patch)
            {
                roleChanges.Add((await request.Content!.ReadFromJsonAsync<ChangeUserRoleCommand>(cancellationToken))!);

                // The API refuses any change to the caller's own role.
                return request.RequestUri!.AbsolutePath == $"/users/{currentUserId}/role"
                    ? new HttpResponseMessage(HttpStatusCode.Conflict)
                    : new HttpResponseMessage(HttpStatusCode.OK);
            }

            if (request.Method == HttpMethod.Put && request.RequestUri!.AbsolutePath.EndsWith("/club-admin", StringComparison.Ordinal))
            {
                ChangeClubAdminCommand command = (await request.Content!.ReadFromJsonAsync<ChangeClubAdminCommand>(cancellationToken))!;
                clubAdminChanges.Add(command);
                if (onClubAdmin is not null)
                {
                    return onClubAdmin(command);
                }

                return new HttpResponseMessage(HttpStatusCode.OK);
            }

            if (request.Method == HttpMethod.Post && request.RequestUri!.AbsolutePath.EndsWith("/password-reset-link", StringComparison.Ordinal))
            {
                linkRequests.Add(request.RequestUri.AbsolutePath);

                if (onCreateLink is not null)
                {
                    return onCreateLink();
                }

                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(new CreatedPasswordResetLink(
                        "q7Vt2mXc9Lk4Rz8N", new DateTime(2026, 12, 27, 14, 5, 0, DateTimeKind.Utc))),
                };
            }

            if (request.Method == HttpMethod.Delete)
            {
                deleteUris.Add(request.RequestUri!.PathAndQuery);

                if (onDelete is not null)
                {
                    return onDelete(request);
                }
            }

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(user),
            };
        }
    }

    private sealed class NullUserHttpMessageHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("null", System.Text.Encoding.UTF8, "application/json"),
            });
        }
    }

    private sealed record class LinkedAthlete(string Name, int? ClubId, DateOnly? NextSwitch);
}
