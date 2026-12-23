using System.Net;
using System.Net.Http.Json;

using AngleSharp.Dom;

using Bunit;
using Bunit.TestDoubles;

using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Web.Client.Features.Meets;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Meets;

public sealed class CreateMeetPageTests : IDisposable
{
    private const string InternationalReason = "Á ekki við um alþjóðleg mót";
    private const string CalcPlacesReason = "Krefst sjálfvirkra úrslita";
    private const string ConfirmIdentifier = "confirm";

    private static readonly string[] TeamSwitchSelectors = ["#is-in-team-competition", "#show-team-points"];

    private readonly BunitContext _context = new();

    private CreateMeetCommand? _sentCommand;

    [Fact]
    public void ShowsInternationalSwitchOff()
    {
        // Arrange
        RegisterHttpClient();

        // Act
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();

        // Assert
        IElement toggle = cut.Find("#is-international");
        toggle.GetAttribute("aria-checked").ShouldBe("false");
        toggle.GetAttribute("aria-label").ShouldBe("Alþjóðlegt mót");
    }

    [Theory]
    [InlineData("Keppnin", new[] { "Án búnaðar", "Alþjóðlegt mót", "Sjálfvirk úrslit", "Met möguleg", "Telur í liðakeppni ársins" })]
    [InlineData("Birting", new[] { "Sýna stöðu félaga á mótssíðunni", "Birta í mótaskrá", "Birta úrslit" })]
    public void GroupsSwitchesInOrder(string group, string[] expectedLabels)
    {
        // Arrange
        RegisterHttpClient();

        // Act
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();

        // Assert
        IElement fieldset = cut.FindAll("fieldset").Single(f => f.QuerySelector("legend")!.TextContent.Trim() == group);
        string[] labels = [.. fieldset.QuerySelectorAll(".toggle-label").Select(l => l.TextContent.Trim())];
        labels.ShouldBe(expectedLabels);
    }

    [Theory]
    [InlineData("#is-raw", "Mótið er klassískt og úrslitin fara á klassíska lista")]
    [InlineData("#is-international", "Keppt fyrir lönd í stað félaga")]
    [InlineData("#calc-places", "Sætin reiknast af lyftunum")]
    [InlineData("#records-possible", "Íslandsmet geta fallið á mótinu")]
    [InlineData("#is-in-team-competition", "Stigin fara í Liðakeppni 2025")]
    [InlineData("#show-team-points", "Stigatafla félaga neðst á síðunni")]
    [InlineData("#published-in-calendar", "Mótið sést á mótasíðunni")]
    [InlineData("#published-results", "Allir sjá úrslitin")]
    public void DescribesSwitchInOneLine(string switchSelector, string hint)
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();

        // Act
        cut.Find("#start-date").Change("2025-06-15");

        // Assert
        AssertHint(cut, switchSelector, hint);
    }

    [Fact]
    public void DescribesTeamCompetitionWithoutYear_WhenNoStartDate()
    {
        // Arrange
        RegisterHttpClient();

        // Act
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();

        // Assert
        AssertHint(cut, "#is-in-team-competition", "Stigin fara í liðakeppni ársins");
    }

    [Fact]
    public void DescribesHiddenResults_WhenPublishedResultsIsOff()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();

        // Act
        cut.Find("#published-results").Click();

        // Assert
        AssertHint(cut, "#published-results", "Aðeins stjórnendur sjá úrslitin");
    }

    [Fact]
    public void ListsEffectsOfDefaultValues()
    {
        // Arrange
        RegisterHttpClient();

        // Act
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();

        // Assert
        EffectLines(cut).ShouldBe(
        [
            "Sést í mótaskránni",
            "Úrslit sjást öllum",
            "Íslandsmet geta fallið",
            "Telur ekki í liðakeppni",
            "Staða félaga sést á mótssíðunni",
        ]);
    }

    [Fact]
    public void ListsEffectsOfChangedValues()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        cut.Find("#start-date").Change("2025-06-15");

        // Act
        cut.Find("#published-in-calendar").Click();
        cut.Find("#published-results").Click();
        cut.Find("#records-possible").Click();
        cut.Find("#is-in-team-competition").Click();
        cut.Find("#show-team-points").Click();

        // Assert
        EffectLines(cut).ShouldBe(
        [
            "Sést ekki í mótaskránni",
            "Aðeins stjórnendur sjá úrslitin",
            "Engin met skráð á mótinu",
            "Telur í Liðakeppni 2025",
            "Staða félaga sést ekki",
        ]);
    }

    [Fact]
    public void ListsTeamCompetitionWithoutYear_WhenNoStartDate()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();

        // Act
        cut.Find("#is-in-team-competition").Click();

        // Assert
        EffectLines(cut).ShouldContain("Telur í liðakeppni ársins");
    }

    [Theory]
    [InlineData("#is-international")]
    [InlineData("#calc-places")]
    public void ListsNoTeamEffects_WhenTeamSwitchesAreLocked(string causeSelector)
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        cut.Find("#is-in-team-competition").Click();

        // Act
        cut.Find(causeSelector).Click();

        // Assert
        string[] lines = EffectLines(cut);
        lines.ShouldContain("Telur ekki í liðakeppni");
        lines.ShouldContain("Staða félaga sést ekki");
    }

    [Fact]
    public void PreviewsMeetHeaderFromCurrentValues()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();

        // Act
        cut.Find("#title").Input("Bikarmót 2027");
        cut.Find("#start-date").Change("2027-04-10");
        cut.Find("#location").Input("Reykjanesbær");
        cut.Find("#is-raw").Click();

        // Assert
        IElement preview = cut.Find("#meet-preview");
        preview.QuerySelector("h2")!.TextContent.ShouldBe("Bikarmót 2027");
        preview.QuerySelector(".meet-header-where")!.TextContent.ShouldBe("10.04.2027, Reykjanesbær");
        string[] tags = [.. preview.QuerySelectorAll(".meet-tag").Select(t => t.TextContent.Trim())];
        tags.ShouldBe(["Kraftlyftingar", "Klassískt"]);
    }

    [Fact]
    public void PreviewsMissingName_WhenTitleIsEmpty()
    {
        // Arrange
        RegisterHttpClient();

        // Act
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();

        // Assert
        cut.Find("#meet-preview h2").TextContent.ShouldBe("Nafn vantar");
    }

    [Fact]
    public void PreviewHasNoPageHeadingOrAdminActions_WhenAdmin()
    {
        // Arrange
        RegisterHttpClient().SetAuthorized("admin").SetRoles("Admin");

        // Act
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();

        // Assert
        IElement preview = cut.Find("#meet-preview");
        preview.QuerySelectorAll("h1").ShouldBeEmpty();
        preview.QuerySelectorAll(".admin-actions").ShouldBeEmpty();
        cut.FindAll("h1").Count.ShouldBe(1);
    }

    [Fact]
    public void OpensPreview_WhenPreviewButtonIsPressed()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        cut.Find("#meet-preview-toggle").GetAttribute("aria-expanded").ShouldBe("false");

        // Act
        cut.Find("#meet-preview-toggle").Click();

        // Assert
        IElement button = cut.Find("#meet-preview-toggle");
        button.TextContent.Trim().ShouldBe("Forskoðun");
        button.GetAttribute("aria-expanded").ShouldBe("true");
        cut.Find("#meet-preview").ClassList.ShouldContain("is-open");
    }

    [Fact]
    public void ShowsCancelThenSave_InSaveBar()
    {
        // Arrange
        RegisterHttpClient();

        // Act
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();

        // Assert
        IElement[] actions = [.. cut.Find(".save-bar").QuerySelectorAll("a, button[type='submit']")];
        actions.Select(a => a.TextContent.Trim()).ShouldBe(["Hætta við", "Vista"]);
        actions[0].GetAttribute("href").ShouldBe("/meets");
    }

    [Fact]
    public void ShowsNoUnsavedChanges_WhenNothingChanged()
    {
        // Arrange
        RegisterHttpClient();

        // Act
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();

        // Assert
        cut.Find(".save-bar-status").TextContent.Trim().ShouldBeEmpty();
    }

    [Fact]
    public void ShowsUnsavedChanges_WhenValueChanges()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();

        // Act
        cut.Find("#records-possible").Click();

        // Assert
        cut.Find(".save-bar-status").TextContent.Trim().ShouldBe("Óvistaðar breytingar");
    }

    [Fact]
    public void ShowsUnsavedChangesAndPreview_WhileTitleIsTyped()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();

        // Act
        cut.Find("#title").Input("B");

        // Assert
        cut.Find(".save-bar-status").TextContent.Trim().ShouldBe("Óvistaðar breytingar");
        cut.Find("#meet-preview h2").TextContent.ShouldBe("B");
    }

    [Fact]
    public void ClearsUnsavedChanges_WhenValueIsReverted()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        cut.Find("#title").Input("Bikarmót");

        // Act
        cut.Find("#title").Input(string.Empty);

        // Assert
        cut.Find(".save-bar-status").TextContent.Trim().ShouldBeEmpty();
    }

    [Fact]
    public void AsksBeforeLeavingPage_WhenThereAreUnsavedChanges()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        cut.Find("#title").Input("Bikarmót");

        // Act & Assert
        cut.FindComponent<NavigationLock>().Instance.ConfirmExternalNavigation.ShouldBeTrue();
    }

    [Fact]
    public void LeavesPageWithoutAsking_WhenNothingChanged()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        NavigationManager navigation = _context.Services.GetRequiredService<NavigationManager>();

        // Act
        navigation.NavigateTo("/meets");

        // Assert
        navigation.Uri.ShouldBe("http://localhost/meets");
        cut.FindComponent<NavigationLock>().Instance.ConfirmExternalNavigation.ShouldBeFalse();
        _context.JSInterop.VerifyNotInvoke(ConfirmIdentifier);
    }

    [Theory]
    [InlineData(false, "http://localhost/")]
    [InlineData(true, "http://localhost/meets")]
    public void FollowsInAppLinkOnlyWhenConfirmed_WhenThereAreUnsavedChanges(bool confirmed, string expectedAddress)
    {
        // Arrange
        RegisterHttpClient();
        _context.JSInterop.Setup<bool>(ConfirmIdentifier, _ => true).SetResult(confirmed);
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        cut.Find("#title").Input("Bikarmót");
        NavigationManager navigation = _context.Services.GetRequiredService<NavigationManager>();

        // Act
        navigation.NavigateTo("/meets");

        // Assert
        cut.WaitForAssertion(() => navigation.Uri.ShouldBe(expectedAddress));
        _context.JSInterop.VerifyInvoke(ConfirmIdentifier);
    }

    [Fact]
    public void LeavesWithoutAsking_AfterSuccessfulSave()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        FillRequiredFields(cut);
        NavigationManager navigation = _context.Services.GetRequiredService<NavigationManager>();

        // Act
        cut.Find("form").Submit();

        // Assert
        cut.WaitForAssertion(() => navigation.Uri.ShouldBe("http://localhost/meets"));
        _context.JSInterop.VerifyNotInvoke(ConfirmIdentifier);
    }

    [Fact]
    public void KeepsValuesAndShowsError_WhenSaveFails()
    {
        // Arrange
        RegisterHttpClient(HttpStatusCode.InternalServerError);
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        FillRequiredFields(cut);
        NavigationManager navigation = _context.Services.GetRequiredService<NavigationManager>();

        // Act
        cut.Find("form").Submit();

        // Assert
        cut.WaitForAssertion(() => cut.Find("#meet-form-error").TextContent.Trim().ShouldBe("Villa kom upp. Reyndu aftur síðar."));
        cut.Find("#title").GetAttribute("value").ShouldBe("Bikarmót");
        cut.Find(".save-bar-status").TextContent.Trim().ShouldBe("Óvistaðar breytingar");
        navigation.Uri.ShouldBe("http://localhost/");
    }

    [Fact]
    public void SendsIsInternational_WhenSwitchedOn()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        cut.Find("#title").Input("Norðurlandamót");
        cut.Find("#start-date").Change("2025-06-15");

        // Act
        cut.Find("#is-international").Click();
        cut.Find("form").Submit();

        // Assert
        cut.WaitForAssertion(() =>
        {
            _sentCommand.ShouldNotBeNull();
            _sentCommand.IsInternational.ShouldBeTrue();
        });
    }

    [Theory]
    [InlineData("#is-in-team-competition")]
    [InlineData("#show-team-points")]
    public void LocksTeamSwitchWithInternationalReason_WhenInternationalIsOn(string switchSelector)
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();

        // Act
        cut.Find("#is-international").Click();

        // Assert
        AssertLocked(cut, switchSelector, InternationalReason);
    }

    [Theory]
    [InlineData("#is-in-team-competition")]
    [InlineData("#show-team-points")]
    public void LocksTeamSwitchWithCalcPlacesReason_WhenCalcPlacesIsOff(string switchSelector)
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();

        // Act
        cut.Find("#calc-places").Click();

        // Assert
        AssertLocked(cut, switchSelector, CalcPlacesReason);
    }

    [Theory]
    [InlineData("#is-in-team-competition")]
    [InlineData("#show-team-points")]
    public void ShowsInternationalReason_WhenBothCausesApply(string switchSelector)
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();

        // Act
        cut.Find("#calc-places").Click();
        cut.Find("#is-international").Click();

        // Assert
        AssertLocked(cut, switchSelector, InternationalReason);
    }

    [Theory]
    [InlineData("#is-international")]
    [InlineData("#calc-places")]
    public void RestoresTeamSwitches_WhenCauseIsUndone(string causeSelector)
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        cut.Find("#is-in-team-competition").Click();
        cut.Find(causeSelector).Click();

        // Act
        cut.Find(causeSelector).Click();

        // Assert
        foreach (string switchSelector in TeamSwitchSelectors)
        {
            IElement toggle = cut.Find(switchSelector);
            toggle.GetAttribute("aria-checked").ShouldBe("true");
            toggle.HasAttribute("disabled").ShouldBeFalse();
        }

        AssertHint(cut, "#is-in-team-competition", "Stigin fara í liðakeppni ársins");
        AssertHint(cut, "#show-team-points", "Stigatafla félaga neðst á síðunni");
    }

    [Theory]
    [InlineData("#is-international")]
    [InlineData("#calc-places")]
    public void SendsTeamSettingsAsFalse_WhenLocked(string causeSelector)
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        FillRequiredFields(cut);
        cut.Find("#is-in-team-competition").Click();

        // Act
        cut.Find(causeSelector).Click();
        cut.Find("form").Submit();

        // Assert
        cut.WaitForAssertion(() =>
        {
            _sentCommand.ShouldNotBeNull();
            _sentCommand.IsInTeamCompetition.ShouldBeFalse();
            _sentCommand.ShowTeamPoints.ShouldBeFalse();
        });
    }

    [Fact]
    public void SendsTeamSettings_WhenNotLocked()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        FillRequiredFields(cut);

        // Act
        cut.Find("#is-in-team-competition").Click();
        cut.Find("form").Submit();

        // Assert
        cut.WaitForAssertion(() =>
        {
            _sentCommand.ShouldNotBeNull();
            _sentCommand.IsInTeamCompetition.ShouldBeTrue();
            _sentCommand.ShowTeamPoints.ShouldBeTrue();
        });
    }

    [Fact]
    public void KeepsCalcPlaces_WhenInternationalIsSwitchedOn()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();
        FillRequiredFields(cut);

        // Act
        cut.Find("#is-international").Click();
        cut.Find("form").Submit();

        // Assert
        cut.Find("#calc-places").GetAttribute("aria-checked").ShouldBe("true");
        cut.WaitForAssertion(() =>
        {
            _sentCommand.ShouldNotBeNull();
            _sentCommand.CalcPlaces.ShouldBeTrue();
        });
    }

    [Fact]
    public void OffersNoBodyWeightSwitch()
    {
        // Arrange
        RegisterHttpClient();

        // Act
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();

        // Assert
        string[] labels = [.. cut.FindAll(".toggle-label").Select(l => l.TextContent.Trim())];
        labels.ShouldContain("Sýna stöðu félaga á mótssíðunni");
        labels.ShouldNotContain("Líkamsþyngd");
    }

    [Fact]
    public void OffersNoLifterTeamSwitch()
    {
        // Arrange
        RegisterHttpClient();

        // Act
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();

        // Assert
        string[] labels = [.. cut.FindAll(".toggle-label").Select(l => l.TextContent.Trim())];
        labels.ShouldContain("Sýna stöðu félaga á mótssíðunni");
        labels.ShouldNotContain("Lið keppanda");
    }

    [Fact]
    public void OffersNoIndividualPointsSwitch()
    {
        // Arrange
        RegisterHttpClient();

        // Act
        IRenderedComponent<CreateMeetPage> cut = _context.Render<CreateMeetPage>();

        // Assert
        string[] labels = [.. cut.FindAll(".toggle-label").Select(l => l.TextContent.Trim())];
        labels.ShouldContain("Sýna stöðu félaga á mótssíðunni");
        labels.ShouldNotContain("Einstaklingsstig");
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    private static void AssertLocked(IRenderedComponent<CreateMeetPage> cut, string switchSelector, string reason)
    {
        IElement toggle = cut.Find(switchSelector);
        toggle.GetAttribute("aria-checked").ShouldBe("false");
        toggle.HasAttribute("disabled").ShouldBeTrue();
        string? hintId = toggle.GetAttribute("aria-describedby");
        hintId.ShouldNotBeNull();
        cut.Find($"#{hintId}").TextContent.ShouldBe(reason);
    }

    private static void AssertHint(IRenderedComponent<CreateMeetPage> cut, string switchSelector, string hint)
    {
        string? hintId = cut.Find(switchSelector).GetAttribute("aria-describedby");
        hintId.ShouldNotBeNull();
        cut.Find($"#{hintId}").TextContent.ShouldBe(hint);
    }

    private static string[] EffectLines(IRenderedComponent<CreateMeetPage> cut) =>
        [.. cut.FindAll("#meet-preview .effects-list li").Select(l => l.TextContent.Trim())];

    private static void FillRequiredFields(IRenderedComponent<CreateMeetPage> cut)
    {
        cut.Find("#title").Input("Bikarmót");
        cut.Find("#start-date").Change("2025-06-15");
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private BunitAuthorizationContext RegisterHttpClient(HttpStatusCode postStatus = HttpStatusCode.Created)
    {
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        CreateMeetPageMockHandler handler = new(postStatus, command => _sentCommand = command);
        HttpClient httpClient = new(handler) { BaseAddress = new Uri("http://localhost") };
        _context.Services.AddSingleton(httpClient);
        return _context.AddAuthorization();
    }

    private sealed class CreateMeetPageMockHandler(HttpStatusCode postStatus, Action<CreateMeetCommand> onPost) : HttpMessageHandler
    {
        private readonly List<MeetTypeSummary> _meetTypes =
        [
            new(1, "Powerlifting", "Styrktarþraut", ["Squat", "Bench", "Deadlift"]),
        ];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Method == HttpMethod.Post)
            {
                onPost((await request.Content!.ReadFromJsonAsync<CreateMeetCommand>(cancellationToken))!);
                return new HttpResponseMessage(postStatus);
            }

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(_meetTypes),
            };
        }
    }
}
