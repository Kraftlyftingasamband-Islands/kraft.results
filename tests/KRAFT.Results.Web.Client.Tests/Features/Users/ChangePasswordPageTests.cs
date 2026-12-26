using System.Net;
using System.Net.Http.Json;

using AngleSharp.Dom;

using Bunit;

using KRAFT.Results.Contracts;
using KRAFT.Results.Web.Client.Features.Auth;
using KRAFT.Results.Web.Client.Features.Users;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Users;

public sealed class ChangePasswordPageTests : IDisposable
{
    private readonly BunitContext _context = new();

    [Fact]
    public void ShowsCancelThenSave_InSaveBar()
    {
        // Arrange
        RegisterHttpClient(HttpStatusCode.OK);

        // Act
        IRenderedComponent<ChangePasswordPage> cut = _context.Render<ChangePasswordPage>();

        // Assert
        IElement[] actions = [.. cut.Find(".save-bar").QuerySelectorAll("a, button[type='submit']")];
        actions.Select(a => a.TextContent.Trim()).ShouldBe(["Hætta við", "Vista"]);
        actions[0].GetAttribute("href").ShouldBe("/");
    }

    [Fact]
    public void ShowsPasswordFieldsInFormCard()
    {
        // Arrange
        RegisterHttpClient(HttpStatusCode.OK);

        // Act
        IRenderedComponent<ChangePasswordPage> cut = _context.Render<ChangePasswordPage>();

        // Assert
        IElement panel = cut.Find(".user-form .form-panel");
        panel.QuerySelector(".form-panel-title")!.TextContent.ShouldBe("Lykilorð");
        string[] fieldIds = [.. panel.QuerySelectorAll("input").Select(i => i.Id ?? string.Empty)];
        fieldIds.ShouldBe(["current-password", "new-password", "confirm-password"]);
    }

    [Fact]
    public void ShowsNoUnsavedChanges_WhenFieldTyped()
    {
        // Arrange
        RegisterHttpClient(HttpStatusCode.OK);
        IRenderedComponent<ChangePasswordPage> cut = _context.Render<ChangePasswordPage>();

        // Act
        cut.Find("#current-password").Change("gamalt-lykilord");

        // Assert
        cut.Find(".save-bar-status").TextContent.Trim().ShouldBeEmpty();
    }

    [Fact]
    public void GoesToLogin_AfterSuccessfulChange()
    {
        // Arrange
        RegisterHttpClient(HttpStatusCode.OK);
        IRenderedComponent<ChangePasswordPage> cut = _context.Render<ChangePasswordPage>();
        FillAllFields(cut);
        NavigationManager navigation = _context.Services.GetRequiredService<NavigationManager>();

        // Act
        cut.Find("form").Submit();

        // Assert
        cut.WaitForAssertion(() => navigation.Uri.ShouldBe("http://localhost/login?reason=password-changed"));
    }

    [Fact]
    public void ShowsErrorAndStays_WhenCurrentPasswordIsWrong()
    {
        // Arrange
        RegisterHttpClient(HttpStatusCode.BadRequest, new ErrorResponse("Users.IncorrectCurrentPassword", "Incorrect"));
        IRenderedComponent<ChangePasswordPage> cut = _context.Render<ChangePasswordPage>();
        FillAllFields(cut);
        NavigationManager navigation = _context.Services.GetRequiredService<NavigationManager>();

        // Act
        cut.Find("form").Submit();

        // Assert
        cut.WaitForAssertion(() => cut.Find("#change-password-error").TextContent.Trim().ShouldBe("Rangt núverandi lykilorð."));
        navigation.Uri.ShouldBe("http://localhost/");
    }

    [Fact]
    public void ShowsMinimumLengthMessage_WhenApiAnswersPasswordTooShort()
    {
        // Arrange
        RegisterHttpClient(HttpStatusCode.BadRequest, new ErrorResponse("Password.TooShort", "Password must be at least 8 characters"));
        IRenderedComponent<ChangePasswordPage> cut = _context.Render<ChangePasswordPage>();
        FillAllFields(cut);

        // Act
        cut.Find("form").Submit();

        // Assert
        cut.WaitForAssertion(() => cut.Find("#change-password-error").TextContent.Trim().ShouldBe("Lykilorð verður að vera a.m.k. 8 stafir."));
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    private static void FillAllFields(IRenderedComponent<ChangePasswordPage> cut)
    {
        cut.Find("#current-password").Change("gamalt-lykilord");
        cut.Find("#new-password").Change("nytt-lykilord");
        cut.Find("#confirm-password").Change("nytt-lykilord");
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void RegisterHttpClient(HttpStatusCode status, ErrorResponse? error = null)
    {
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        _context.Services.AddSingleton<TimeProvider>(new ManualTimeProvider());
        _context.Services.AddAuthServices();
        ChangePasswordHttpMessageHandler handler = new(status, error);
        HttpClient httpClient = new(handler) { BaseAddress = new Uri("http://localhost") };
        _context.Services.AddSingleton(httpClient);
    }

    private sealed class ChangePasswordHttpMessageHandler(HttpStatusCode status, ErrorResponse? error) : HttpMessageHandler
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
