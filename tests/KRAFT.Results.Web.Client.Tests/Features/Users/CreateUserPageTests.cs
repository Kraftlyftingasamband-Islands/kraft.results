using System.Net;
using System.Net.Http.Json;

using AngleSharp.Dom;

using Bunit;

using KRAFT.Results.Contracts;
using KRAFT.Results.Web.Client.Features.Users;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Users;

public sealed class CreateUserPageTests : IDisposable
{
    private const string ConfirmIdentifier = "confirm";

    private readonly BunitContext _context = new();

    [Fact]
    public void ShowsCancelThenSave_InSaveBar()
    {
        // Arrange
        RegisterHttpClient();

        // Act
        IRenderedComponent<CreateUserPage> cut = _context.Render<CreateUserPage>();

        // Assert
        IElement[] actions = [.. cut.Find(".save-bar").QuerySelectorAll("a, button[type='submit']")];
        actions.Select(a => a.TextContent.Trim()).ShouldBe(["Hætta við", "Vista"]);
        actions[0].GetAttribute("href").ShouldBe("/users");
    }

    [Fact]
    public void ShowsNoUnsavedChanges_WhenNothingTyped()
    {
        // Arrange
        RegisterHttpClient();

        // Act
        IRenderedComponent<CreateUserPage> cut = _context.Render<CreateUserPage>();

        // Assert
        cut.Find(".save-bar-status").TextContent.Trim().ShouldBeEmpty();
        cut.FindComponent<NavigationLock>().Instance.ConfirmExternalNavigation.ShouldBeFalse();
    }

    [Theory]
    [InlineData("#username")]
    [InlineData("#firstname")]
    [InlineData("#lastname")]
    [InlineData("#email")]
    [InlineData("#password")]
    public void ShowsUnsavedChanges_WhenFieldTyped(string fieldSelector)
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateUserPage> cut = _context.Render<CreateUserPage>();

        // Act
        cut.Find(fieldSelector).Change("a");

        // Assert
        cut.Find(".save-bar-status").TextContent.Trim().ShouldBe("Óvistaðar breytingar");
        cut.FindComponent<NavigationLock>().Instance.ConfirmExternalNavigation.ShouldBeTrue();
    }

    [Fact]
    public void AsksBeforeLeavingPage_WhenFieldTyped()
    {
        // Arrange
        RegisterHttpClient();
        _context.JSInterop.Setup<bool>(ConfirmIdentifier, _ => true).SetResult(false);
        IRenderedComponent<CreateUserPage> cut = _context.Render<CreateUserPage>();
        cut.Find("#firstname").Change("Jon");
        NavigationManager navigation = _context.Services.GetRequiredService<NavigationManager>();

        // Act
        navigation.NavigateTo("/users");

        // Assert
        cut.WaitForAssertion(() => _context.JSInterop.VerifyInvoke(ConfirmIdentifier));
        navigation.Uri.ShouldBe("http://localhost/");
    }

    [Fact]
    public void LeavesWithoutAsking_AfterSuccessfulSave()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateUserPage> cut = _context.Render<CreateUserPage>();
        FillAllFields(cut);
        NavigationManager navigation = _context.Services.GetRequiredService<NavigationManager>();

        // Act
        cut.Find("form").Submit();

        // Assert
        cut.WaitForAssertion(() => navigation.Uri.ShouldBe("http://localhost/users"));
        _context.JSInterop.VerifyNotInvoke(ConfirmIdentifier);
    }

    [Theory]
    [InlineData(HttpStatusCode.Conflict, "Notandanafn eða tölvupóstfang er þegar í notkun.")]
    [InlineData(HttpStatusCode.InternalServerError, "Villa kom upp. Reyndu aftur síðar.")]
    public void KeepsValuesAndShowsError_WhenSaveFails(HttpStatusCode status, string expectedError)
    {
        // Arrange
        RegisterHttpClient(status);
        IRenderedComponent<CreateUserPage> cut = _context.Render<CreateUserPage>();
        FillAllFields(cut);
        NavigationManager navigation = _context.Services.GetRequiredService<NavigationManager>();

        // Act
        cut.Find("form").Submit();

        // Assert
        cut.WaitForAssertion(() => cut.Find("#create-error").TextContent.Trim().ShouldBe(expectedError));
        cut.Find("#username").GetAttribute("value").ShouldBe("jon");
        cut.Find(".save-bar-status").TextContent.Trim().ShouldBe("Óvistaðar breytingar");
        navigation.Uri.ShouldBe("http://localhost/");
    }

    [Fact]
    public void ShowsMinimumLengthMessageAndDoesNotSave_WhenPasswordHasSevenCharacters()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateUserPage> cut = _context.Render<CreateUserPage>();
        FillAllFields(cut);
        cut.Find("#password").Change("1234567");
        NavigationManager navigation = _context.Services.GetRequiredService<NavigationManager>();

        // Act
        cut.Find("form").Submit();

        // Assert
        cut.Find(".validation-message").TextContent.Trim().ShouldBe("Lykilorð verður að vera a.m.k. 8 stafir.");
        navigation.Uri.ShouldBe("http://localhost/");
    }

    [Fact]
    public void ShowsMinimumLengthMessage_WhenApiAnswersPasswordTooShort()
    {
        // Arrange
        RegisterHttpClient(HttpStatusCode.BadRequest, new ErrorResponse("Password.TooShort", "Password must be at least 8 characters"));
        IRenderedComponent<CreateUserPage> cut = _context.Render<CreateUserPage>();
        FillAllFields(cut);

        // Act
        cut.Find("form").Submit();

        // Assert
        cut.WaitForAssertion(() => cut.Find("#create-error").TextContent.Trim().ShouldBe("Lykilorð verður að vera a.m.k. 8 stafir."));
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    private static void FillAllFields(IRenderedComponent<CreateUserPage> cut)
    {
        cut.Find("#username").Change("jon");
        cut.Find("#firstname").Change("Jon");
        cut.Find("#lastname").Change("Jonsson");
        cut.Find("#email").Change("jon@example.com");
        cut.Find("#password").Change("Lykilord123");
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void RegisterHttpClient(HttpStatusCode postStatus = HttpStatusCode.Created, ErrorResponse? error = null)
    {
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        StatusHttpMessageHandler handler = new(postStatus, error);
        HttpClient httpClient = new(handler) { BaseAddress = new Uri("http://localhost") };
        _context.Services.AddSingleton(httpClient);
        _context.AddAuthorization();
    }

    private sealed class StatusHttpMessageHandler(HttpStatusCode status, ErrorResponse? error) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            HttpResponseMessage response = new(status);

            if (error is not null)
            {
                response.Content = JsonContent.Create(error);
            }

            return Task.FromResult(response);
        }
    }
}
