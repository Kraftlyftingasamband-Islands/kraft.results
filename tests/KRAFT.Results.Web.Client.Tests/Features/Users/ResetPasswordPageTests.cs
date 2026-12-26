using System.Net;
using System.Net.Http.Json;

using Bunit;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Users;
using KRAFT.Results.Web.Client.Features.Auth;
using KRAFT.Results.Web.Client.Features.Users;
using KRAFT.Results.Web.Client.Tests.Features.Auth;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Users;

public sealed class ResetPasswordPageTests : IDisposable
{
    private const string Token = "q7Vt2mXc9Lk4Rz8N";
    private const string DeadLinkMessage = "Hlekkurinn er útrunninn eða hefur þegar verið notaður. Hafðu samband við KRAFT til að fá nýjan.";

    private readonly BunitContext _context = new();
    private readonly ManualTimeProvider _clock = new();
    private readonly List<(string Path, string Body)> _requests = [];

    public ResetPasswordPageTests()
    {
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        _context.Services.AddSingleton<TimeProvider>(_clock);
        _context.Services.AddAuthServices();
    }

    [Fact]
    public void ShowsNewPasswordForm_WhenTheLinkWorks()
    {
        // Arrange
        UseApi(checkStatus: HttpStatusCode.OK);

        // Act
        IRenderedComponent<ResetPasswordPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find("form"));
        cut.Find("h1").TextContent.ShouldBe("Nýtt lykilorð");
        cut.Find("label[for='new-password']").TextContent.ShouldBe("Nýtt lykilorð");
        cut.Find("#new-password-hint").TextContent.ShouldBe("Að minnsta kosti 8 stafir");
        cut.Find("label[for='confirm-password']").TextContent.ShouldBe("Nýtt lykilorð aftur");
        cut.Find("button[type='submit']").TextContent.Trim().ShouldBe("Vista lykilorð");
    }

    [Fact]
    public void ShowsOnlyTheDeadLinkMessage_WhenTheLinkNoLongerWorks()
    {
        // Arrange
        UseApi(checkStatus: HttpStatusCode.BadRequest);

        // Act
        IRenderedComponent<ResetPasswordPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find("[role='alert']").TextContent.ShouldBe(DeadLinkMessage));
        cut.Find("h1").TextContent.ShouldBe("Nýtt lykilorð");
        cut.FindAll("form").ShouldBeEmpty();
        AngleSharp.Dom.IElement back = cut.Find(".login-links a");
        back.TextContent.ShouldBe("Til baka í innskráningu");
        back.GetAttribute("href").ShouldBe("/login");
    }

    [Fact]
    public void ChecksTheLinkWithTheTokenInTheBody()
    {
        // Arrange
        UseApi(checkStatus: HttpStatusCode.OK);

        // Act
        IRenderedComponent<ResetPasswordPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => _requests.ShouldHaveSingleItem());
        _requests[0].Path.ShouldBe("/users/password-reset/check");
        _requests[0].Body.ShouldContain(Token);
    }

    [Fact]
    public void SendsTheTokenAndBothPasswords_WhenSubmitted()
    {
        // Arrange
        UseApi(checkStatus: HttpStatusCode.OK);
        IRenderedComponent<ResetPasswordPage> cut = Render();
        cut.WaitForAssertion(() => cut.Find("form"));
        FillFields(cut, "nytt-lykilord", "nytt-lykilord");

        // Act
        cut.Find("form").Submit();

        // Assert
        cut.WaitForAssertion(() => _requests.Count.ShouldBe(2));
        _requests[1].Path.ShouldBe("/users/password-reset");
        _requests[1].Body.ShouldBe("""{"token":"q7Vt2mXc9Lk4Rz8N","newPassword":"nytt-lykilord","confirmNewPassword":"nytt-lykilord"}""");
    }

    [Fact]
    public void GoesToLoginWithConfirmation_AfterReset()
    {
        // Arrange
        UseApi(checkStatus: HttpStatusCode.OK);
        IRenderedComponent<ResetPasswordPage> cut = Render();
        cut.WaitForAssertion(() => cut.Find("form"));
        FillFields(cut, "nytt-lykilord", "nytt-lykilord");
        NavigationManager navigation = _context.Services.GetRequiredService<NavigationManager>();

        // Act
        cut.Find("form").Submit();

        // Assert
        cut.WaitForAssertion(() => navigation.Uri.ShouldBe("http://localhost/login?reason=password-changed"));
    }

    [Fact]
    public async Task LogsOutASignedInVisitor_AfterReset()
    {
        // Arrange
        UseApi(checkStatus: HttpStatusCode.OK);
        JwtAuthenticationStateProvider auth = _context.Services.GetRequiredService<JwtAuthenticationStateProvider>();
        auth.MarkUserAsAuthenticated(TestJwt.ExpiringAt(_clock.GetUtcNow().AddMinutes(30)));
        IRenderedComponent<ResetPasswordPage> cut = Render();
        await cut.WaitForAssertionAsync(() => cut.Find("form"));
        FillFields(cut, "nytt-lykilord", "nytt-lykilord");
        NavigationManager navigation = _context.Services.GetRequiredService<NavigationManager>();

        // Act
        await cut.Find("form").SubmitAsync();

        // Assert
        await cut.WaitForAssertionAsync(() => navigation.Uri.ShouldEndWith("/login?reason=password-changed"));
        AuthenticationState state = await auth.GetAuthenticationStateAsync();
        state.User.Identity!.IsAuthenticated.ShouldBeFalse();
    }

    [Fact]
    public void ShowsTheDeadLinkMessage_WhenTheLinkDiesBeforeSubmit()
    {
        // Arrange
        UseApi(checkStatus: HttpStatusCode.OK, resetError: ErrorCodes.UsersPasswordResetLinkDead);
        IRenderedComponent<ResetPasswordPage> cut = Render();
        cut.WaitForAssertion(() => cut.Find("form"));
        FillFields(cut, "nytt-lykilord", "nytt-lykilord");

        // Act
        cut.Find("form").Submit();

        // Assert
        cut.WaitForAssertion(() => cut.Find("[role='alert']").TextContent.ShouldBe(DeadLinkMessage));
        cut.FindAll("form").ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Users.PasswordsDoNotMatch", "Nýju lykilorðin passa ekki saman.")]
    [InlineData("Password.TooShort", "Lykilorð verður að vera a.m.k. 8 stafir.")]
    [InlineData("Password.Empty", "Lykilorð má ekki vera tómt.")]
    public void ShowsTheApiError_AndKeepsTheForm(string code, string message)
    {
        // Arrange
        UseApi(checkStatus: HttpStatusCode.OK, resetError: code);
        IRenderedComponent<ResetPasswordPage> cut = Render();
        cut.WaitForAssertion(() => cut.Find("form"));
        FillFields(cut, "nytt-lykilord", "nytt-lykilord");

        // Act
        cut.Find("form").Submit();

        // Assert
        cut.WaitForAssertion(() => cut.Find("#reset-password-error").TextContent.Trim().ShouldBe(message));
        cut.Find("form").ShouldNotBeNull();
    }

    [Fact]
    public void ShowsMinimumLengthMessage_WithoutCallingTheApi_ForSevenCharacters()
    {
        // Arrange
        UseApi(checkStatus: HttpStatusCode.OK);
        IRenderedComponent<ResetPasswordPage> cut = Render();
        cut.WaitForAssertion(() => cut.Find("form"));
        FillFields(cut, "1234567", "1234567");

        // Act
        cut.Find("form").Submit();

        // Assert
        cut.Find(".validation-message").TextContent.ShouldBe("Lykilorð verður að vera a.m.k. 8 stafir.");
        _requests.Count.ShouldBe(1);
    }

    [Fact]
    public void ShowsMismatchMessage_WithoutCallingTheApi_WhenPasswordsDiffer()
    {
        // Arrange
        UseApi(checkStatus: HttpStatusCode.OK);
        IRenderedComponent<ResetPasswordPage> cut = Render();
        cut.WaitForAssertion(() => cut.Find("form"));
        FillFields(cut, "nytt-lykilord", "annad-lykilord");

        // Act
        cut.Find("form").Submit();

        // Assert
        cut.Find(".validation-message").TextContent.ShouldBe("Lykilorðin passa ekki saman.");
        _requests.Count.ShouldBe(1);
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    private static void FillFields(IRenderedComponent<ResetPasswordPage> cut, string newPassword, string confirmNewPassword)
    {
        cut.Find("#new-password").Change(newPassword);
        cut.Find("#confirm-password").Change(confirmNewPassword);
    }

    private IRenderedComponent<ResetPasswordPage> Render() =>
        _context.Render<ResetPasswordPage>(p => p.Add(c => c.Token, Token));

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void UseApi(HttpStatusCode checkStatus, string? resetError = null)
    {
        ResetPasswordHttpMessageHandler handler = new(_requests, checkStatus, resetError);
        HttpClient httpClient = new(handler) { BaseAddress = new Uri("http://localhost") };
        _context.Services.AddSingleton(httpClient);
    }

    private sealed class ResetPasswordHttpMessageHandler(
        List<(string Path, string Body)> requests,
        HttpStatusCode checkStatus,
        string? resetError) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            requests.Add((request.RequestUri!.AbsolutePath, body));

            if (request.RequestUri.AbsolutePath == "/users/password-reset/check")
            {
                return checkStatus == HttpStatusCode.OK
                    ? new HttpResponseMessage(HttpStatusCode.OK)
                    : Error(ErrorCodes.UsersPasswordResetLinkDead);
            }

            return resetError is null ? new HttpResponseMessage(HttpStatusCode.OK) : Error(resetError);
        }

        private static HttpResponseMessage Error(string code) =>
            new(HttpStatusCode.BadRequest) { Content = JsonContent.Create(new ErrorResponse(code, "description")) };
    }
}
