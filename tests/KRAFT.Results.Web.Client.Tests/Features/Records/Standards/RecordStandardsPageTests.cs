using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using System.Text.Json;

using AngleSharp.Dom;

using Bunit;
using Bunit.TestDoubles;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Eras;
using KRAFT.Results.Contracts.Records;
using KRAFT.Results.Web.Client.Components;
using KRAFT.Results.Web.Client.Features.Records.Standards;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Records.Standards;

public sealed class RecordStandardsPageTests : IDisposable
{
    private const string WeightMessage = "Þyngd þarf að vera á bilinu 0,5 til 1500 kg í hálfum kílóum.";
    private const string Address = "/records/m/open/standards?equipmentType=classic";

    private static readonly EraSummary OlderEra = new(1, "Fyrir ÍSÍ", "fyrir-isi", new DateOnly(2000, 1, 1), new DateOnly(2009, 12, 31), false, true, false);
    private static readonly EraSummary CurrentEra = new(2, "ÍSÍ", "isi", new DateOnly(2011, 1, 1), new DateOnly(2099, 12, 31), true, true, true);
    private static readonly string[] LiftSlugs = ["squat", "bench", "deadlift", "total", "bench-single", "deadlift-single"];

    private readonly BunitContext _context = new();
    private StandardsHandler? _handler;

    private BunitNavigationManager Navigation => _context.Services.GetRequiredService<BunitNavigationManager>();

    [Fact]
    public void IsReachedAtTheStandardsAddressOfABoard()
    {
        typeof(RecordStandardsPage).GetCustomAttributes<RouteAttribute>()
            .Select(route => route.Template)
            .ShouldBe(["/records/{Gender}/{AgeCategory}/standards"]);
    }

    [Fact]
    public void RequiresTheAdminRole()
    {
        typeof(RecordStandardsPage).GetCustomAttribute<AuthorizeAttribute>()!.Roles.ShouldBe("Admin");
    }

    [Theory]
    [InlineData(Address, "/records/standards?gender=m&ageCategory=open&equipmentType=classic")]
    [InlineData("/records/m/open/standards", "/records/standards?gender=m&ageCategory=open&equipmentType=classic")]
    [InlineData("/records/m/open/standards?equipmentType=equipped&era=fyrir-isi", "/records/standards?gender=m&ageCategory=open&equipmentType=equipped&era=fyrir-isi")]
    public void ReadsTheStandardsOfTheBoardInTheAddress(string address, string expected)
    {
        // Arrange
        Register();

        // Act
        RenderAt(address);

        // Assert
        Eventually.Assert(() => _handler!.StandardsRequest.ShouldBe(expected));
    }

    [Theory]
    [InlineData(Address, "Karlar · Opinn flokkur · Án búnaðar · ÍSÍ")]
    [InlineData("/records/m/open/standards?equipmentType=equipped&era=fyrir-isi", "Karlar · Opinn flokkur · Með búnaði · Fyrir ÍSÍ")]
    [InlineData("/records/m/open/standards?era=isi-2028", "Karlar · Opinn flokkur · Án búnaðar · isi-2028")]
    public void NamesTheBoardUnderTheHeading(string address, string expected)
    {
        // Arrange
        Register();

        // Act
        IRenderedComponent<RecordStandardsPage> cut = RenderAt(address);

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("h1").TextContent.ShouldBe("Íslenskir staðlar");
            cut.Find(".std-board").TextContent.Trim().ShouldBe(expected);
        });
    }

    [Fact]
    public void ExplainsWhatAStandardMeans()
    {
        // Arrange
        Register();

        // Act
        IRenderedComponent<RecordStandardsPage> cut = RenderAt(Address);

        // Assert
        cut.WaitForAssertion(() => cut.Find(".std-intro").TextContent.Trim()
            .ShouldBe("Lyfta þarf að vera þyngri en staðallinn til að teljast Íslandsmet. Tómur reitur þýðir enginn staðall."));
    }

    [Fact]
    public void ShowsARowPerWeightClass_AndAColumnPerLift()
    {
        // Arrange
        Register();

        // Act
        IRenderedComponent<RecordStandardsPage> cut = RenderAt(Address);

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.FindAll("tbody th").Select(th => th.TextContent.Trim()).ShouldBe(["83", "93"]);
            cut.FindAll("thead th.std-col").Select(th => th.TextContent.Trim()).ShouldBe(
                ["Hnébeygja", "Bekkpressa", "Réttstöðulyfta", "Samtala", "Bekkpressa (stök grein)", "Réttstöðulyfta (stök grein)"]);
            cut.Find("#standard-93-m-bench-single").GetAttribute("aria-label").ShouldBe("93 kg, Bekkpressa (stök grein)");
        });
    }

    [Fact]
    public void FillsTheFieldsWithTheStoredWeights()
    {
        // Arrange
        Register();

        // Act
        IRenderedComponent<RecordStandardsPage> cut = RenderAt(Address);

        // Assert
        cut.WaitForAssertion(() =>
        {
            Value(cut, "#standard-83-m-squat").ShouldBe("200,0");
            Value(cut, "#standard-83-m-bench").ShouldBe("132,5");
            Value(cut, "#standard-93-m-squat").ShouldBe(string.Empty);
        });
    }

    [Theory]
    [InlineData("deadlift", "250,0", "Jón Jónsson")]
    [InlineData("total", "–", "Anna Ólafsdóttir")]
    public void ShowsAStandardWithALifterAsText(string lift, string weight, string lifter)
    {
        // Arrange
        Register();

        // Act
        IRenderedComponent<RecordStandardsPage> cut = RenderAt(Address);

        // Assert
        cut.WaitForAssertion(() =>
        {
            IElement cell = cut.Find($"td[data-slot='83-m-{lift}']");
            cell.QuerySelectorAll("input").ShouldBeEmpty();
            cell.QuerySelector(".std-weight")!.TextContent.Trim().ShouldBe(weight);
            cell.QuerySelector(".std-lifter")!.TextContent.Trim().ShouldBe(lifter);
        });
    }

    [Fact]
    public void OffersAButtonPerLift_OpeningOnTheTotal()
    {
        // Arrange
        Register();

        // Act
        IRenderedComponent<RecordStandardsPage> cut = RenderAt(Address);

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.FindAll(".switch-seg button").Select(b => b.TextContent.Trim())
                .ShouldBe(["Beygja", "Bekkur", "Rétt", "Samtala", "Bekkur (stök)", "Rétt (stök)"]);
            PressedLift(cut).ShouldBe("Samtala");
            cut.Find("td[data-slot='93-m-total']").ClassList.ShouldContain("is-selected");
        });
    }

    [Fact]
    public void SwitchingLift_KeepsWhatWasTyped_WithoutNavigating()
    {
        // Arrange
        Register();
        IRenderedComponent<RecordStandardsPage> cut = RenderLoaded();
        string address = Navigation.Uri;
        Type(cut, "#standard-93-m-total", "600");

        // Act
        cut.FindAll(".switch-seg button").First(b => b.TextContent.Trim() == "Beygja").Click();

        // Assert
        PressedLift(cut).ShouldBe("Beygja");
        cut.Find("td[data-slot='93-m-squat']").ClassList.ShouldContain("is-selected");
        cut.Find("td[data-slot='93-m-total']").ClassList.ShouldNotContain("is-selected");
        Value(cut, "#standard-93-m-total").ShouldBe("600");
        Navigation.Uri.ShouldBe(address);
    }

    [Theory]
    [InlineData(Address, "/records/m/open?equipmentType=classic")]
    [InlineData("/records/m/open/standards?equipmentType=equipped&era=fyrir-isi", "/records/m/open?equipmentType=equipped&era=fyrir-isi")]
    public void OffersSaveAndCancelBackToTheBoard(string address, string board)
    {
        // Arrange
        Register();

        // Act
        IRenderedComponent<RecordStandardsPage> cut = RenderAt(address);

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find(".save-bar-cancel").TextContent.ShouldBe("Hætta við");
            cut.Find(".save-bar-cancel").GetAttribute("href").ShouldBe(board);
            cut.Find(".save-bar button[type='submit']").TextContent.Trim().ShouldBe("Vista");
        });
    }

    [Theory]
    [InlineData("#standard-83-m-squat", "205", true)]
    [InlineData("#standard-83-m-squat", "", true)]
    [InlineData("#standard-83-m-squat", "abc", true)]
    [InlineData("#standard-83-m-squat", "200", false)]
    [InlineData("#standard-83-m-squat", "200.0", false)]
    [InlineData("#standard-93-m-squat", "  ", false)]
    public void WarnsOfUnsavedChanges_OnlyWhenAWeightDiffers(string field, string text, bool unsaved)
    {
        // Arrange
        Register();
        IRenderedComponent<RecordStandardsPage> cut = RenderLoaded();

        // Act
        Type(cut, field, text);

        // Assert
        cut.Find(".save-bar-status").TextContent.Contains("Óvistaðar breytingar", StringComparison.Ordinal).ShouldBe(unsaved);
        cut.FindComponent<NavigationLock>().Instance.ConfirmExternalNavigation.ShouldBe(unsaved);
    }

    [Fact]
    public async Task Saving_SendsOnlyTheChangedFields_AndGoesBackToTheBoard()
    {
        // Arrange
        Register();
        IRenderedComponent<RecordStandardsPage> cut = RenderLoaded("/records/m/open/standards?equipmentType=equipped&era=fyrir-isi");
        Type(cut, "#standard-83-m-squat", "202.5");
        Type(cut, "#standard-83-m-bench", " ");
        Type(cut, "#standard-93-m-total", "600");
        Type(cut, "#standard-93-m-squat", "  ");

        // Act
        await cut.Find("form").SubmitAsync();

        // Assert
        await Eventually.AssertAsync(() => Navigation.Uri.ShouldBe("http://localhost/records/m/open?equipmentType=equipped&era=fyrir-isi"));
        SaveRecordStandardsCommand command = _handler!.Saved.ShouldHaveSingleItem();
        command.Gender.ShouldBe("m");
        command.AgeCategory.ShouldBe("open");
        command.EquipmentType.ShouldBe("equipped");
        command.Era.ShouldBe("fyrir-isi");
        command.Entries.ShouldBe(
        [
            new RecordStandardEntry("83-m", "squat", 202.5m),
            new RecordStandardEntry("83-m", "bench", null),
            new RecordStandardEntry("93-m", "total", 600m),
        ]);
    }

    [Fact]
    public async Task SavingWithoutChanges_SendsNothing_AndGoesBackToTheBoard()
    {
        // Arrange
        Register();
        IRenderedComponent<RecordStandardsPage> cut = RenderLoaded();
        Type(cut, "#standard-83-m-squat", "200");

        // Act
        await cut.Find("form").SubmitAsync();

        // Assert
        await Eventually.AssertAsync(() => Navigation.Uri.ShouldBe("http://localhost/records/m/open?equipmentType=classic"));
        _handler!.Saved.ShouldBeEmpty();
    }

    [Fact]
    public async Task Saving_LeavesAnUntouchedStoredWeightOutsideTheRuleAlone()
    {
        // Arrange
        List<RecordStandard> standards = MakeStandards();
        standards[0] = standards[0] with { Weight = 202.25m };
        standards[1] = standards[1] with { Weight = 0.25m };
        Register(standards: standards);
        IRenderedComponent<RecordStandardsPage> cut = RenderLoaded();
        Type(cut, "#standard-83-m-bench", "100");

        // Act
        await cut.Find("form").SubmitAsync();

        // Assert
        await Eventually.AssertAsync(() => _handler!.Saved.ShouldHaveSingleItem().Entries
            .ShouldBe([new RecordStandardEntry("83-m", "bench", 100m)]));
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("1.000,5")]
    [InlineData("0")]
    [InlineData("-5")]
    [InlineData("1500,5")]
    [InlineData("100,25")]
    public async Task Saving_RejectsAWeightOutsideTheRule(string text)
    {
        // Arrange
        Register();
        IRenderedComponent<RecordStandardsPage> cut = RenderLoaded();
        Type(cut, "#standard-93-m-squat", text);
        Type(cut, "#standard-83-m-squat", "205");

        // Act
        await cut.Find("form").SubmitAsync();

        // Assert
        await cut.WaitForAssertionAsync(() =>
        {
            IElement field = cut.Find("#standard-93-m-squat");
            field.GetAttribute("aria-invalid").ShouldBe("true");
            cut.Find($"#{field.GetAttribute("aria-describedby")}").TextContent.ShouldBe(WeightMessage);
        });
        _handler!.Saved.ShouldBeEmpty();
        Value(cut, "#standard-93-m-squat").ShouldBe(text);
    }

    [Theory]
    [InlineData("0,5")]
    [InlineData("1500")]
    public async Task Saving_AcceptsTheLimitsOfTheRule(string text)
    {
        // Arrange
        Register();
        IRenderedComponent<RecordStandardsPage> cut = RenderLoaded();
        Type(cut, "#standard-93-m-squat", text);

        // Act
        await cut.Find("form").SubmitAsync();

        // Assert
        await Eventually.AssertAsync(() => _handler!.Saved.ShouldHaveSingleItem());
        cut.FindAll("[aria-invalid='true']").ShouldBeEmpty();
    }

    [Fact]
    public async Task Saving_MarksEveryInvalidField_AndMovesToTheFirstInGridOrder()
    {
        // Arrange
        Register();
        IRenderedComponent<RecordStandardsPage> cut = RenderLoaded();
        Type(cut, "#standard-93-m-squat", "abc");
        Type(cut, "#standard-83-m-bench-single", "0");

        // Act
        await cut.Find("form").SubmitAsync();

        // Assert
        await Eventually.AssertAsync(() => _context.JSInterop.Invocations["Kraftresults.focusField"]
            .ShouldHaveSingleItem().Arguments.ShouldBe(["standard-83-m-bench-single"]));
        cut.FindAll("[aria-invalid='true']").Count.ShouldBe(2);
        cut.FindAll(".std-error").Count.ShouldBe(2);
        PressedLift(cut).ShouldBe("Bekkur (stök)");
    }

    [Fact]
    public async Task TypingInAnInvalidField_ClearsItsMessage()
    {
        // Arrange
        Register();
        IRenderedComponent<RecordStandardsPage> cut = RenderLoaded();
        Type(cut, "#standard-93-m-squat", "abc");
        await cut.Find("form").SubmitAsync();
        await cut.WaitForAssertionAsync(() => cut.Find(".std-error"));

        // Act
        Type(cut, "#standard-93-m-squat", "100");

        // Assert
        await cut.WaitForAssertionAsync(() => cut.FindAll(".std-error").ShouldBeEmpty());
    }

    [Theory]
    [InlineData(HttpStatusCode.Conflict, ErrorCodes.RecordsStandardHasLifter, "Staðli sem er skráður á keppanda er ekki hægt að breyta.")]
    [InlineData(HttpStatusCode.Conflict, "Other.Code", "Villa kom upp. Reyndu aftur síðar.")]
    [InlineData(HttpStatusCode.BadRequest, ErrorCodes.RecordsInvalidStandardSlot, "Villa kom upp. Reyndu aftur síðar.")]
    [InlineData(HttpStatusCode.InternalServerError, null, "Villa kom upp. Reyndu aftur síðar.")]
    [InlineData(HttpStatusCode.Conflict, null, "Villa kom upp. Reyndu aftur síðar.")]
    [InlineData(null, null, "Villa kom upp. Reyndu aftur síðar.")]
    public async Task AFailedSave_ShowsWhy_AndKeepsWhatWasTyped(HttpStatusCode? status, string? code, string message)
    {
        // Arrange
        Register(saveStatus: status, saveErrorCode: code);
        IRenderedComponent<RecordStandardsPage> cut = RenderLoaded();
        string address = Navigation.Uri;
        Type(cut, "#standard-93-m-squat", "300");

        // Act
        await cut.Find("form").SubmitAsync();

        // Assert
        await cut.WaitForAssertionAsync(() => cut.Find("[role='alert']").TextContent.Trim().ShouldBe(message));
        Value(cut, "#standard-93-m-squat").ShouldBe("300");
        cut.Find(".save-bar-status").TextContent.ShouldContain("Óvistaðar breytingar");
        Navigation.Uri.ShouldBe(address);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void ShowsALoadError_WithoutAGrid_WhenEitherReadFails(bool failStandards, bool failEras)
    {
        // Arrange
        Register(failStandards: failStandards, failEras: failEras);

        // Act
        IRenderedComponent<RecordStandardsPage> cut = RenderAt(Address);

        // Assert
        cut.WaitForAssertion(() => cut.Find("[role='alert']").TextContent.ShouldContain("Villa kom upp við að sækja staðla."));
        cut.FindAll("table").ShouldBeEmpty();
    }

    [Fact]
    public void ShowsAnEmptyState_WithoutASaveBar_ForABoardWithoutWeightClasses()
    {
        // Arrange
        Register(standards: []);

        // Act
        IRenderedComponent<RecordStandardsPage> cut = RenderAt(Address);

        // Assert
        cut.WaitForAssertion(() => cut.Find(".empty-state").TextContent.ShouldBe("Engir þyngdarflokkar fundust."));
        cut.FindAll(".save-bar").ShouldBeEmpty();
    }

    public void Dispose()
    {
        _context.Dispose();
        _handler?.Dispose();
    }

    private static string Value(IRenderedComponent<RecordStandardsPage> cut, string field) =>
        cut.Find(field).GetAttribute("value") ?? string.Empty;

    private static void Type(IRenderedComponent<RecordStandardsPage> cut, string field, string text) =>
        cut.Find(field).Input(text);

    private static string PressedLift(IRenderedComponent<RecordStandardsPage> cut) =>
        cut.Find(".switch-seg button[aria-pressed='true']").TextContent.Trim();

    private static List<RecordStandard> MakeStandards()
    {
        List<RecordStandard> standards = [];

        foreach (string weightClass in (string[])["83", "93"])
        {
            standards.AddRange(LiftSlugs.Select(lift => new RecordStandard(weightClass, $"{weightClass}-m", lift, null, null)));
        }

        standards[0] = standards[0] with { Weight = 200m };
        standards[1] = standards[1] with { Weight = 132.5m };
        standards[2] = standards[2] with { Weight = 250m, Athlete = "Jón Jónsson" };
        standards[3] = standards[3] with { Athlete = "Anna Ólafsdóttir" };
        return standards;
    }

    private IRenderedComponent<RecordStandardsPage> RenderAt(string address)
    {
        Navigation.NavigateTo(address);

        return _context.Render<RecordStandardsPage>(parameters => parameters
            .Add(p => p.Gender, "m")
            .Add(p => p.AgeCategory, "open"));
    }

    private IRenderedComponent<RecordStandardsPage> RenderLoaded(string address = Address)
    {
        IRenderedComponent<RecordStandardsPage> cut = RenderAt(address);
        cut.WaitForAssertion(() => cut.Find("table"));
        return cut;
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void Register(
        List<RecordStandard>? standards = null,
        bool failStandards = false,
        bool failEras = false,
        HttpStatusCode? saveStatus = HttpStatusCode.NoContent,
        string? saveErrorCode = null)
    {
        _handler = new StandardsHandler(standards ?? MakeStandards(), failStandards, failEras, saveStatus, saveErrorCode);
        _context.Services.AddSingleton(new HttpClient(_handler) { BaseAddress = new Uri("http://localhost") });
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
    }

    // A null save status stands for a request that gets no answer.
    private sealed class StandardsHandler(
        List<RecordStandard> standards,
        bool failStandards,
        bool failEras,
        HttpStatusCode? saveStatus,
        string? saveErrorCode) : HttpMessageHandler
    {
        public string? StandardsRequest { get; private set; }

        public List<SaveRecordStandardsCommand> Saved { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Method == HttpMethod.Put && request.RequestUri!.AbsolutePath == "/records/standards")
            {
                Saved.Add((await request.Content!.ReadFromJsonAsync<SaveRecordStandardsCommand>(JsonSerializerOptions.Web, cancellationToken))!);

                if (saveStatus is not HttpStatusCode status)
                {
                    throw new HttpRequestException("No answer");
                }

                HttpResponseMessage response = new(status);

                if (saveErrorCode is not null)
                {
                    response.Content = JsonContent.Create(new ErrorResponse(saveErrorCode, "description"));
                }

                return response;
            }

            if (request.RequestUri!.AbsolutePath == "/eras")
            {
                return failEras
                    ? new HttpResponseMessage(HttpStatusCode.InternalServerError)
                    : new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create<EraSummary[]>([OlderEra, CurrentEra]) };
            }

            StandardsRequest = request.RequestUri.PathAndQuery;

            return failStandards
                ? new HttpResponseMessage(HttpStatusCode.InternalServerError)
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(standards) };
        }
    }
}
