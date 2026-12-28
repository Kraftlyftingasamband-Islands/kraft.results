using System.Net;
using System.Net.Http.Json;

using AngleSharp.Dom;

using Bunit;

using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.Web.Client.Features.Meets.Registrations;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Meets.Registrations;

public sealed class RegisterLifterDialogTests : IDisposable
{
    private readonly BunitContext _context = new();
    private readonly FakeHttpHandler _httpHandler = new();
    private readonly HttpClient _httpClient;

    public RegisterLifterDialogTests()
    {
        _httpClient = new HttpClient(_httpHandler) { BaseAddress = new Uri("http://localhost") };
        _context.Services.AddSingleton(_httpClient);
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
    }

    [Fact]
    public async Task SetsAndDisablesAgeCategory_WhenOneIsOffered()
    {
        // Arrange
        _httpHandler.Options = [Option("junior", "Unglingaflokkur")];

        // Act
        IRenderedComponent<RegisterLifterDialog> cut = await ChooseLifterAsync();

        // Assert
        IElement age = cut.Find("#register-lifter-dialog-age");
        age.HasAttribute("disabled").ShouldBeTrue();
        age.ClassList.ShouldContain("select-locked");
        age.GetAttribute("value").ShouldBe("junior");
        age.QuerySelectorAll("option").Select(o => o.TextContent).ShouldBe(["Unglingaflokkur"]);
        cut.Find("label[for=register-lifter-dialog-age]").TextContent.ShouldBe("Aldursflokkur");
    }

    [Fact]
    public async Task RegistersTheOnlyAgeCategory_WhenOneIsOffered()
    {
        // Arrange
        _httpHandler.Options = [Option("junior", "Unglingaflokkur")];
        IRenderedComponent<RegisterLifterDialog> cut = await ChooseLifterAsync();

        // Act
        await cut.Find("#register-lifter-dialog-weight").ChangeAsync(new ChangeEventArgs { Value = "5" });
        await cut.Find("form").SubmitAsync();

        // Assert
        _httpHandler.Registered.ShouldNotBeNull().AgeCategorySlug.ShouldBe("junior");
    }

    [Fact]
    public async Task KeepsAgeCategoryEnabled_WhenSeveralAreOffered()
    {
        // Arrange
        _httpHandler.Options = [Option("junior", "Unglingaflokkur"), Option("open", "Opinn flokkur")];

        // Act
        IRenderedComponent<RegisterLifterDialog> cut = await ChooseLifterAsync();

        // Assert
        IElement age = cut.Find("#register-lifter-dialog-age");
        age.HasAttribute("disabled").ShouldBeFalse();
        age.ClassList.ShouldNotContain("select-locked");
        age.QuerySelectorAll("option").Select(o => o.GetAttribute("value")).ShouldBe(["junior", "open"]);
    }

    public void Dispose()
    {
        _context.Dispose();
        _httpClient.Dispose();
        _httpHandler.Dispose();
    }

    private static NominationAgeCategoryOption Option(string slug, string title) =>
        new(slug, title, [new NominationWeightCategoryOption(5, "69")]);

    private async Task<IRenderedComponent<RegisterLifterDialog>> ChooseLifterAsync()
    {
        IRenderedComponent<RegisterLifterDialog> cut = _context.Render<RegisterLifterDialog>(p => p
            .Add(c => c.MeetSlug, "im-unglinga-2027")
            .Add(c => c.StartDate, new DateOnly(2027, 2, 6))
            .Add(c => c.Window, NominationWindow.Open)
            .Add(c => c.AgeGroups, MeetAgeGroups.Juniors));

        await cut.InvokeAsync(() => cut.Instance.ShowAsync());
        await cut.Find("#register-lifter-dialog-search").InputAsync(new ChangeEventArgs { Value = "Guðný" });
        await cut.Find(".nomination-dialog-result").ClickAsync(new());
        return cut;
    }

    private sealed class FakeHttpHandler : HttpMessageHandler
    {
        public IReadOnlyList<NominationAgeCategoryOption> Options { get; set; } = [];

        public CreateNominationCommand? Registered { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string path = request.RequestUri!.AbsolutePath;

            if (path == "/athletes")
            {
                return Json(new List<AthleteSummary> { new("gudny-synisdottir", "Guðný Sýnisdóttir", 2005, "f", [], 3, "Kf. Hvönn", true) });
            }

            if (path.EndsWith("/nominations/check", StringComparison.Ordinal))
            {
                return Json(new NominationCandidateCheck("gudny-synisdottir", "Guðný Sýnisdóttir", "Kf. Hvönn", [], false, null, new DateOnly(2026, 2, 6), Options));
            }

            if (request.Method == HttpMethod.Post && path.EndsWith("/nominations", StringComparison.Ordinal))
            {
                Registered = await request.Content!.ReadFromJsonAsync<CreateNominationCommand>(cancellationToken);
                return new HttpResponseMessage(HttpStatusCode.Created);
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }

        private static HttpResponseMessage Json<T>(T value) => new(HttpStatusCode.OK) { Content = JsonContent.Create(value) };
    }
}
