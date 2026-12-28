using System.Net;
using System.Net.Http.Json;

using AngleSharp.Dom;

using Bunit;

using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Web.Client.Features.Meets.Components.Entry;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Meets.Components.Entry;

public sealed class AddParticipantFormTests : IDisposable
{
    private readonly BunitContext _context = new();
    private readonly FakeHttpHandler _httpHandler = new();
    private readonly HttpClient _httpClient;

    public AddParticipantFormTests()
    {
        _httpClient = new HttpClient(_httpHandler) { BaseAddress = new Uri("http://localhost") };
        _context.Services.AddSingleton(_httpClient);
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
    }

    [Fact]
    public void DisablesAgeCategoryWithoutLock_BeforeALifterIsPicked()
    {
        // Act
        IRenderedComponent<AddParticipantForm> cut = Render();

        // Assert
        IElement age = cut.Find("#age-category-select");
        age.HasAttribute("disabled").ShouldBeTrue();
        age.ClassList.ShouldNotContain("select-locked");
    }

    [Fact]
    public async Task SetsAndLocksAgeCategory_WhenPickedLifterHasOne()
    {
        // Arrange
        _httpHandler.EligibleAgeCategorySlugs = ["junior"];

        // Act
        IRenderedComponent<AddParticipantForm> cut = await PickLifterAsync();

        // Assert
        IElement age = cut.Find("#age-category-select");
        age.HasAttribute("disabled").ShouldBeTrue();
        age.ClassList.ShouldContain("select-locked");
        age.QuerySelectorAll("option").Select(o => o.GetAttribute("value")).ShouldBe(["junior"]);
        age.QuerySelector("option")!.HasAttribute("selected").ShouldBeTrue();
        cut.Find("label[for=age-category-select]").TextContent.ShouldBe("Aldursflokkur");
    }

    [Fact]
    public async Task KeepsAgeCategoryEnabled_WhenPickedLifterHasSeveral()
    {
        // Arrange
        _httpHandler.EligibleAgeCategorySlugs = ["junior", "open"];

        // Act
        IRenderedComponent<AddParticipantForm> cut = await PickLifterAsync();

        // Assert
        IElement age = cut.Find("#age-category-select");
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

    private IRenderedComponent<AddParticipantForm> Render() =>
        _context.Render<AddParticipantForm>(p => p
            .Add(c => c.MeetId, 42)
            .Add(c => c.MeetStartDate, new DateOnly(2027, 2, 6))
            .Add(c => c.MeetTitle, "Íslandsmeistaramót unglinga"));

    private async Task<IRenderedComponent<AddParticipantForm>> PickLifterAsync()
    {
        IRenderedComponent<AddParticipantForm> cut = Render();
        await cut.Find("#athlete-input").InputAsync(new ChangeEventArgs { Value = "Æsa" });
        await cut.Find("#athlete-option-0").MouseDownAsync(new());
        return cut;
    }

    private sealed class FakeHttpHandler : HttpMessageHandler
    {
        public IReadOnlyList<string> EligibleAgeCategorySlugs { get; set; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.RequestUri!.AbsolutePath == "/athletes")
            {
                List<AthleteSummary> athletes = [new("aesa-daemisdottir", "Æsa Dæmisdóttir", 2006, "f", EligibleAgeCategorySlugs, 2, "Kf. Birki", true)];
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(athletes) });
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        }
    }
}
