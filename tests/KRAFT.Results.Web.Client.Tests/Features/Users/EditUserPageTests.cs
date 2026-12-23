using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;

using Bunit;
using Bunit.TestDoubles;

using KRAFT.Results.Contracts.Users;
using KRAFT.Results.Web.Client.Features.Users;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Users;

public sealed class EditUserPageTests : IDisposable
{
    private readonly BunitContext _context = new();
    private readonly List<ChangeUserRoleCommand> _roleChanges = [];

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
    public void ShowsOnlyAdminSwitch_WithItsLabelAndHint()
    {
        // Arrange
        RegisterHttpClient();

        // Act
        IRenderedComponent<EditUserPage> cut = _context.Render<EditUserPage>(
            p => p.Add(c => c.UserId, 1));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.FindAll("button[role='switch']").Select(s => s.Id).ToList().ShouldBe(["role-admin"]);
            cut.Find(".toggle-label").TextContent.Trim().ShouldBe("Stjórnandi");
            cut.Find("#role-admin").GetAttribute("aria-label").ShouldBe("Stjórnandi");
            cut.Find(".toggle-hint").TextContent.Trim().ShouldBe("Getur breytt öllu, líka notendum og félögum");
        });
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
        cut.WaitForAssertion(() => navigation.Uri.ShouldBe("http://localhost/users"));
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
        RegisterHttpClient(onDelete: () => new HttpResponseMessage(status));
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
        RegisterHttpClient(onDelete: () => throw new HttpRequestException("Server error"));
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
        RegisterHttpClient(onDelete: () => new HttpResponseMessage(HttpStatusCode.InternalServerError));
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
        RegisterHttpClient(onDelete: () => new HttpResponseMessage(HttpStatusCode.NoContent));
        IRenderedComponent<EditUserPage> cut = RenderLoaded();
        cut.Find("#firstname").Change("Nyr");
        NavigationManager navigation = _context.Services.GetRequiredService<NavigationManager>();

        // Act
        cut.Find("#delete-user-dialog .btn-confirm").Click();

        // Assert
        cut.WaitForAssertion(() => navigation.Uri.ShouldBe("http://localhost/users"));
        _context.JSInterop.VerifyNotInvoke("confirm");
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    private IRenderedComponent<EditUserPage> RenderLoaded()
    {
        IRenderedComponent<EditUserPage> cut = _context.Render<EditUserPage>(
            p => p.Add(c => c.UserId, 1));
        cut.WaitForAssertion(() => cut.Find("#delete-user-button"));
        return cut;
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void RegisterHttpClient(bool delay = false, int currentUserId = 99, Func<HttpResponseMessage>? onDelete = null)
    {
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        EditUserPageMockHandler handler = new(_roleChanges, delay, onDelete);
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

    private sealed class EditUserPageMockHandler(List<ChangeUserRoleCommand> roleChanges, bool delay = false, Func<HttpResponseMessage>? onDelete = null) : HttpMessageHandler
    {
        private readonly UserEditDetails _user = new(
            FirstName: "Jon",
            LastName: "Jonsson",
            Email: "jon@example.com",
            Roles: ["Admin"]);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (delay)
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }

            if (request.Method == HttpMethod.Patch)
            {
                roleChanges.Add((await request.Content!.ReadFromJsonAsync<ChangeUserRoleCommand>(cancellationToken))!);
                return new HttpResponseMessage(HttpStatusCode.OK);
            }

            if (request.Method == HttpMethod.Delete && onDelete is not null)
            {
                return onDelete();
            }

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(_user),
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
}
