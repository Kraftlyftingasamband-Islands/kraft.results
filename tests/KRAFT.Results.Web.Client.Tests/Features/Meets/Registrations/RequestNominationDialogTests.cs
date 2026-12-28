using System.Net;
using System.Net.Http.Json;

using AngleSharp.Dom;

using Bunit;

using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.Web.Client.Features.Meets.Registrations;

using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Meets.Registrations;

public sealed class RequestNominationDialogTests : IDisposable
{
    private readonly BunitContext _context = new();
    private readonly FakeHttpHandler _httpHandler = new();
    private readonly HttpClient _httpClient;

    public RequestNominationDialogTests()
    {
        _httpClient = new HttpClient(_httpHandler) { BaseAddress = new Uri("http://localhost") };
        _context.Services.AddSingleton(_httpClient);
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
    }

    [Fact]
    public async Task SetsAndDisablesAgeCategory_WhenOneIsOffered()
    {
        // Act
        IRenderedComponent<RequestNominationDialog> cut = await AskAsync([Option("junior", "Unglingaflokkur")]);

        // Assert
        IElement age = cut.Find("select[aria-label=Aldursflokkur]");
        age.HasAttribute("disabled").ShouldBeTrue();
        age.ClassList.ShouldContain("select-locked");
        age.GetAttribute("value").ShouldBe("junior");
        age.QuerySelectorAll("option").Select(o => o.TextContent).ShouldBe(["Unglingaflokkur"]);
    }

    [Fact]
    public async Task SendsTheOnlyAgeCategory_WhenOneIsOffered()
    {
        // Arrange
        IRenderedComponent<RequestNominationDialog> cut = await AskAsync([Option("junior", "Unglingaflokkur")]);

        // Act
        await cut.Find("form").SubmitAsync();

        // Assert
        _httpHandler.Sent.ShouldNotBeNull().AgeCategorySlug.ShouldBe("junior");
    }

    [Fact]
    public async Task KeepsAgeCategoryEnabled_WhenSeveralAreOffered()
    {
        // Act
        IRenderedComponent<RequestNominationDialog> cut = await AskAsync([Option("junior", "Unglingaflokkur"), Option("open", "Opinn flokkur")]);

        // Assert
        IElement age = cut.Find("select[aria-label=Aldursflokkur]");
        age.HasAttribute("disabled").ShouldBeFalse();
        age.ClassList.ShouldNotContain("select-locked");
        age.QuerySelectorAll("option").Select(o => o.GetAttribute("value")).ShouldBe(["junior", "open"]);
    }

    [Fact]
    public async Task DisablesAgeCategory_WhenChangingARequestWithOneOffered()
    {
        // Arrange
        IRenderedComponent<RequestNominationDialog> cut = _context.Render<RequestNominationDialog>();
        MyRegistration request = new(
            MeetSlug: "im-unglinga-2027",
            MeetTitle: "Íslandsmeistaramót unglinga",
            StartDate: new DateOnly(2027, 2, 6),
            AgeGroups: MeetAgeGroups.Juniors,
            AgeCategory: "Unglingaflokkur",
            WeightCategory: "69 kg",
            Status: MyRegistrationStatus.Waiting,
            RemovalReason: null,
            Ineligibility: [],
            JoinedOn: null,
            MemberRequiredFrom: new DateOnly(2026, 2, 6),
            NominationId: 7,
            AnswerBy: new DateOnly(2027, 1, 16),
            DeclineReason: null,
            AgeCategorySlug: "junior",
            WeightCategoryId: 5,
            Options: [Option("junior", "Unglingaflokkur")]);

        // Act
        await cut.InvokeAsync(() => cut.Instance.ShowEditAsync(request));

        // Assert
        IElement age = cut.Find("select[aria-label=Aldursflokkur]");
        age.HasAttribute("disabled").ShouldBeTrue();
        age.ClassList.ShouldContain("select-locked");
    }

    public void Dispose()
    {
        _context.Dispose();
        _httpClient.Dispose();
        _httpHandler.Dispose();
    }

    private static NominationAgeCategoryOption Option(string slug, string title) =>
        new(slug, title, [new NominationWeightCategoryOption(5, "69")]);

    private async Task<IRenderedComponent<RequestNominationDialog>> AskAsync(IReadOnlyList<NominationAgeCategoryOption> options)
    {
        IRenderedComponent<RequestNominationDialog> cut = _context.Render<RequestNominationDialog>();
        RequestableMeet meet = new(
            MeetSlug: "im-unglinga-2027",
            MeetTitle: "Íslandsmeistaramót unglinga",
            StartDate: new DateOnly(2027, 2, 6),
            IsChampionship: true,
            AgeGroups: MeetAgeGroups.Juniors,
            AnswerBy: new DateOnly(2027, 1, 16),
            ClubTitle: "Kf. Hvönn",
            HasKennitala: true,
            Refusals: [],
            JoinedOn: null,
            MemberRequiredFrom: new DateOnly(2026, 2, 6),
            Options: options,
            SuggestedWeightCategoryId: 5);

        await cut.InvokeAsync(() => cut.Instance.ShowAsync(meet));
        return cut;
    }

    private sealed class FakeHttpHandler : HttpMessageHandler
    {
        public RequestNominationCommand? Sent { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Method == HttpMethod.Post && request.RequestUri!.AbsolutePath.EndsWith("/nominations/requests", StringComparison.Ordinal))
            {
                Sent = await request.Content!.ReadFromJsonAsync<RequestNominationCommand>(cancellationToken);
                return new HttpResponseMessage(HttpStatusCode.Created);
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }
    }
}
