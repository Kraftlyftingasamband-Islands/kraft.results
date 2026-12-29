using System.Net;
using System.Net.Http.Json;

using AngleSharp.Dom;

using Bunit;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.Web.Client.Features.Platforms;

using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Platforms;

public sealed class WeighInPartTests : IDisposable
{
    private static readonly Discipline[] Powerlifting = [Discipline.Squat, Discipline.Bench, Discipline.Deadlift];

    private readonly BunitContext _context = new();
    private readonly WeighInApi _api = new();
    private readonly HttpClient _httpClient;

    public WeighInPartTests()
    {
        _httpClient = new HttpClient(_api) { BaseAddress = new Uri("https://api.example.com") };
        _context.Services.AddSingleton(_httpClient);
    }

    [Fact]
    public void ListsTheFirstGroupInTheOrderGiven_WithHowManyAreWeighed()
    {
        // Arrange
        _api.Current = new MeetWeighIn(
            "Íslandsmót",
            Powerlifting,
            [
                new WeighInGroup(11, 1, [Weighed("hakon", "Hákon Leifsson", 1, "Karlar 74 kg", 73.4m, new Opener(Discipline.Squat, 197.5m), new Opener(Discipline.Bench, 120m)), Waiting("edda", "Edda Björk", 3, "Konur 63 kg", "63")]),
                new WeighInGroup(12, 2, [Waiting("kjartan", "Kjartan", 5, "Karlar 83 kg", "83")]),
            ],
            []);

        // Act
        IRenderedComponent<WeighInPart> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".wi-header h2").TextContent.ShouldBe("Vigtun, holl 1"));
        cut.Find(".wi-header .wi-muted").TextContent.ShouldBe("1 af 2 vigtaðir, í röð eftir rásnúmeri");
        cut.FindAll(".wi-row .wi-name").Select(n => n.TextContent).ShouldBe(["Hákon Leifsson", "Edda Björk"]);
        cut.FindAll(".wi-row .wi-info")[0].TextContent.ShouldBe("Karlar 74 kg, vigtaði 73,40. Opnar á 197,5 / 120,0 / –");
        cut.FindAll(".wi-row .wi-info")[1].TextContent.ShouldBe("Konur 63 kg");
        cut.FindAll(".wi-row > button").Select(b => b.TextContent).ShouldBe(["Breyta", "Vigta"]);
        cut.FindAll(".wi-groups button").Select(b => b.TextContent).ShouldBe(["Holl 1", "Holl 2"]);
    }

    [Fact]
    public void ListsLiftersWithoutAGroupUnderAnHolls()
    {
        // Arrange
        _api.Current = new MeetWeighIn("Íslandsmót", Powerlifting, [new WeighInGroup(11, 1, [])], [Waiting("seinn", "Seinn", null, "Karlar 93 kg", "93")]);
        IRenderedComponent<WeighInPart> cut = Render();
        cut.WaitForAssertion(() => cut.FindAll(".wi-groups button").Count.ShouldBe(2));

        // Act
        cut.FindAll(".wi-groups button").Single(b => b.TextContent == "Án holls").Click();

        // Assert
        cut.Find(".wi-header h2").TextContent.ShouldBe("Vigtun, án holls");
        cut.Find(".wi-row .wi-name").TextContent.ShouldBe("Seinn");
        cut.Find(".wi-row .wi-lot").TextContent.ShouldBe("–");
    }

    [Fact]
    public void SavesBodyWeightOpenersAndSettings_InOneRequest()
    {
        // Arrange
        _api.Current = new MeetWeighIn("Íslandsmót", Powerlifting, [new WeighInGroup(11, 1, [Waiting("edda", "Edda Björk", 3, "Konur 63 kg", "63")])], []);
        IRenderedComponent<WeighInPart> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".wi-row > button").TextContent.ShouldBe("Vigta"));
        cut.Find(".wi-row > button").Click();

        // Act
        Field(cut, "Líkamsþyngd").Change("62,35");
        Field(cut, "Hnébeygja, opnun").Change("100.5");
        Field(cut, "Réttstöðulyfta, opnun").Change("120");
        Field(cut, "Hnébeygjustatíf, hæð").Change("8");
        cut.Find("select[aria-label='Hnébeygjustatíf, staða']").Change(nameof(SquatRackPosition.LeftIn));
        Field(cut, "Bekkpressustatíf, öryggi").Change("2");
        Field(cut, "Bekkpressustatíf, athugasemd").Change("Fætur á kubbum");
        cut.Find("form.wi-form").Submit();

        // Assert
        cut.WaitForAssertion(() => _api.Saved.ShouldHaveSingleItem().Slug.ShouldBe("edda"));
        WeighInCommand command = _api.Saved[0].Command;
        command.BodyWeight.ShouldBe(62.35m);
        command.Openers.ShouldBe([new Opener(Discipline.Squat, 100.5m), new Opener(Discipline.Deadlift, 120m)]);
        command.Settings.ShouldBe(new RackSettings(8, SquatRackPosition.LeftIn, null, null, 2, null, "Fætur á kubbum"));
    }

    [Fact]
    public void OffersTheFourPositionsInOrder_StartingOnBein()
    {
        // Arrange
        _api.Current = new MeetWeighIn("Íslandsmót", Powerlifting, [new WeighInGroup(11, 1, [Waiting("edda", "Edda Björk", 3, "Konur 63 kg", "63")])], []);
        IRenderedComponent<WeighInPart> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".wi-row > button").TextContent.ShouldBe("Vigta"));

        // Act
        cut.Find(".wi-row > button").Click();

        // Assert
        IElement select = cut.Find("select[aria-label='Hnébeygjustatíf, staða']");
        select.QuerySelectorAll("option").Select(o => o.TextContent).ShouldBe(["Bein", "Inn", "Vinstri inn", "Hægri inn"]);
        select.QuerySelectorAll("option").Single(o => o.HasAttribute("selected")).TextContent.ShouldBe("Bein");
    }

    [Fact]
    public void FillsTheFormWithWhatWasSaved_WhenChangingAWeighedLifter()
    {
        // Arrange
        WeighInLifter weighed = Weighed("hakon", "Hákon", 1, "Karlar 74 kg", 73.4m, new Opener(Discipline.Bench, 120m)) with { Settings = RackSettings.None with { BenchRackHeight = 5 } };
        _api.Current = new MeetWeighIn("Íslandsmót", Powerlifting, [new WeighInGroup(11, 1, [weighed])], []);
        IRenderedComponent<WeighInPart> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".wi-row > button").TextContent.ShouldBe("Breyta"));

        // Act
        cut.Find(".wi-row > button").Click();

        // Assert
        Field(cut, "Líkamsþyngd").GetAttribute("value").ShouldBe("73,40");
        Field(cut, "Bekkpressa, opnun").GetAttribute("value").ShouldBe("120,0");
        Field(cut, "Hnébeygja, opnun").GetAttribute("value").ShouldBeNullOrEmpty();
        Field(cut, "Bekkpressustatíf, hæð").GetAttribute("value").ShouldBe("5");
    }

    [Fact]
    public void ShowsOnlyTheSettingsOfLiftsTheMeetContests()
    {
        // Arrange
        _api.Current = new MeetWeighIn("Íslandsmót", [Discipline.Bench], [new WeighInGroup(11, 1, [Waiting("a", "Ari", 1, "Karlar 83 kg", "83")])], []);
        IRenderedComponent<WeighInPart> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".wi-row > button").TextContent.ShouldBe("Vigta"));

        // Act
        cut.Find(".wi-row > button").Click();

        // Assert
        cut.FindAll(".wi-form h4").Select(h => h.TextContent).ShouldBe(["Bekkpressustatíf"]);
        cut.FindAll(".wi-form input").Select(i => i.GetAttribute("aria-label")).ShouldBe(
            ["Líkamsþyngd", "Bekkpressa, opnun", "Bekkpressustatíf, hæð", "Bekkpressustatíf, öryggi", "Bekkpressustatíf, blokkir", "Bekkpressustatíf, athugasemd"]);
    }

    [Fact]
    public void KeepsWhatWasTyped_AndShowsTheResultsPageMessage_WhenBodyWeightIsOutsideTheRegisteredClass()
    {
        // Arrange
        _api.Current = new MeetWeighIn("Íslandsmót", Powerlifting, [new WeighInGroup(11, 1, [Waiting("edda", "Edda", 3, "Konur 63 kg", "63")])], []);
        _api.SaveError = ErrorCodes.MeetsOutsideRegisteredWeightClass;
        IRenderedComponent<WeighInPart> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".wi-row > button").TextContent.ShouldBe("Vigta"));
        cut.Find(".wi-row > button").Click();
        Field(cut, "Líkamsþyngd").Change("63,5");
        Field(cut, "Hnébeygja, opnun").Change("100");

        // Act
        cut.Find("form.wi-form").Submit();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".wi-error").TextContent.ShouldBe("63,50 kg er utan 63 kg flokks"));
        Field(cut, "Líkamsþyngd").GetAttribute("value").ShouldBe("63,5");
        Field(cut, "Hnébeygja, opnun").GetAttribute("value").ShouldBe("100");
    }

    [Fact]
    public void SendsNothing_WithoutABodyWeight()
    {
        // Arrange
        _api.Current = new MeetWeighIn("Íslandsmót", Powerlifting, [new WeighInGroup(11, 1, [Waiting("edda", "Edda", 3, "Konur 63 kg", "63")])], []);
        IRenderedComponent<WeighInPart> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".wi-row > button").TextContent.ShouldBe("Vigta"));
        cut.Find(".wi-row > button").Click();

        // Act
        cut.Find("form.wi-form").Submit();

        // Assert
        cut.Find(".wi-error").TextContent.ShouldBe("Sláðu inn líkamsþyngd.");
        _api.Saved.ShouldBeEmpty();
    }

    public void Dispose()
    {
        _context.Dispose();
        _httpClient.Dispose();
        _api.Dispose();
    }

    private static WeighInLifter Waiting(string slug, string name, int? lotNo, string classLabel, string registeredClass) =>
        new(slug, name, lotNo, classLabel, registeredClass, null, null, [], RackSettings.None);

    private static WeighInLifter Weighed(string slug, string name, int lotNo, string classLabel, decimal bodyWeight, params Opener[] openers) =>
        new(slug, name, lotNo, classLabel, null, 100 + lotNo, bodyWeight, openers, RackSettings.None);

    private static AngleSharp.Dom.IElement Field(IRenderedComponent<WeighInPart> cut, string label) =>
        cut.Find($"input[aria-label='{label}']");

    private IRenderedComponent<WeighInPart> Render() =>
        _context.Render<WeighInPart>(parameters => parameters.Add(p => p.Slug, "test-meet"));

    private sealed class WeighInApi : HttpMessageHandler
    {
        internal MeetWeighIn Current { get; set; } = null!;

        internal string? SaveError { get; set; }

        internal List<(string Slug, WeighInCommand Command)> Saved { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string path = request.RequestUri!.AbsolutePath;

            if (request.Method == HttpMethod.Get && path == "/meets/test-meet/preparation/weigh-in")
            {
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(Current) };
            }

            if (request.Method == HttpMethod.Put && path.StartsWith("/meets/test-meet/preparation/weigh-in/", StringComparison.Ordinal))
            {
                if (SaveError is not null)
                {
                    return new HttpResponseMessage(HttpStatusCode.Conflict) { Content = JsonContent.Create(new ErrorResponse(SaveError, SaveError)) };
                }

                Saved.Add((path.Split('/')[^1], (await request.Content!.ReadFromJsonAsync<WeighInCommand>(cancellationToken))!));
                return new HttpResponseMessage(HttpStatusCode.NoContent);
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }
    }
}
