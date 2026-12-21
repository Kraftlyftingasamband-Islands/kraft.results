using Bunit;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Web.Client;
using KRAFT.Results.Web.Client.Components;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Components;

public sealed class AttemptPillTests : IDisposable
{
    private readonly BunitContext _context = new();

    [Fact]
    public void FailedAttemptSpan_HasAriaLabelAndPillBadClass()
    {
        // Arrange
        MeetAttempt attempt = CreateAttempt(weight: 200.5m, isGood: false);

        // Act
        IRenderedComponent<AttemptPill> cut = _context.Render<AttemptPill>(
            p => p.Add(c => c.Attempt, attempt));

        // Assert
        AngleSharp.Dom.IElement span = cut.Find("span");
        span.GetAttribute("aria-label").ShouldBe($"{DisplayFormat.Weight(200.5m)} kg – ógilt");
        span.GetAttribute("role").ShouldBe("img");
        span.ClassList.ShouldContain("pill-bad");
    }

    [Fact]
    public void FailedAttemptButton_HasSameAriaLabel_WhenClickable()
    {
        // Arrange
        MeetAttempt attempt = CreateAttempt(weight: 200.5m, isGood: false);

        // Act
        IRenderedComponent<AttemptPill> cut = _context.Render<AttemptPill>(
            p => p.Add(c => c.Attempt, attempt)
                  .Add(c => c.OnClick, () => { }));

        // Assert
        AngleSharp.Dom.IElement button = cut.Find("button.pill-clickable");
        button.GetAttribute("aria-label").ShouldBe($"{DisplayFormat.Weight(200.5m)} kg – ógilt");
        button.ClassList.ShouldContain("pill-bad");
    }

    [Fact]
    public void ZeroWeightAttempt_RendersSkippedWithoutAriaLabel()
    {
        // Arrange
        MeetAttempt attempt = CreateAttempt(weight: 0m, isGood: false);

        // Act
        IRenderedComponent<AttemptPill> cut = _context.Render<AttemptPill>(
            p => p.Add(c => c.Attempt, attempt));

        // Assert
        AngleSharp.Dom.IElement span = cut.Find("span");
        span.ClassList.ShouldContain("pill-skipped");
        span.ClassList.ShouldNotContain("pill-bad");
        span.HasAttribute("aria-label").ShouldBeFalse();
    }

    [Fact]
    public void GoodAttempt_HasNoAriaLabel()
    {
        // Arrange
        MeetAttempt attempt = CreateAttempt(weight: 200.5m, isGood: true);

        // Act
        IRenderedComponent<AttemptPill> cut = _context.Render<AttemptPill>(
            p => p.Add(c => c.Attempt, attempt));

        // Assert
        AngleSharp.Dom.IElement span = cut.Find("span");
        span.ClassList.ShouldContain("pill-good");
        span.HasAttribute("aria-label").ShouldBeFalse();
    }

    [Fact]
    public void GoodRecordAttempt_RendersButtonWithPillRecordClassAndMetAriaLabel()
    {
        // Arrange
        MeetAttempt attempt = CreateRecordAttempt(["Opinn flokkur"], []);

        // Act
        IRenderedComponent<AttemptPill> cut = _context.Render<AttemptPill>(
            p => p.Add(c => c.Attempt, attempt));

        // Assert
        AngleSharp.Dom.IElement button = cut.Find("button.pill-record");
        button.GetAttribute("type").ShouldBe("button");
        button.GetAttribute("aria-label").ShouldBe($"{DisplayFormat.Weight(200.5m)} kg – Met");
        button.TextContent.ShouldContain(DisplayFormat.Weight(200.5m));
    }

    [Fact]
    public void RecordAttempt_TooltipListsFullMeetAndSingleLiftCategoriesOnSeparateLines()
    {
        // Arrange
        MeetAttempt attempt = CreateRecordAttempt(
            ["Öldungaflokkur 3", "Öldungaflokkur 4"],
            ["Öldungaflokkur 4"]);

        // Act
        IRenderedComponent<AttemptPill> cut = _context.Render<AttemptPill>(
            p => p.Add(c => c.Attempt, attempt));

        // Assert
        cut.FindAll("[role=tooltip] .tip-line").Select(l => l.TextContent).ShouldBe(
            ["Met: Öldungaflokkur 3, Öldungaflokkur 4", "Met í stakri grein: Öldungaflokkur 4"]);
    }

    [Fact]
    public void RecordAttempt_WithOnlySingleLiftRecord_ShowsOnlySingleLiftLine()
    {
        // Arrange
        MeetAttempt attempt = CreateRecordAttempt([], ["Öldungaflokkur 1"]);

        // Act
        IRenderedComponent<AttemptPill> cut = _context.Render<AttemptPill>(
            p => p.Add(c => c.Attempt, attempt));

        // Assert
        cut.FindAll("[role=tooltip] .tip-line").Select(l => l.TextContent).ShouldBe(
            ["Met í stakri grein: Öldungaflokkur 1"]);
    }

    [Fact]
    public void RecordAttempt_IsDescribedByItsTooltip()
    {
        // Arrange
        MeetAttempt attempt = CreateRecordAttempt(["Opinn flokkur"], []);

        // Act
        IRenderedComponent<AttemptPill> cut = _context.Render<AttemptPill>(
            p => p.Add(c => c.Attempt, attempt));

        // Assert
        string? describedBy = cut.Find("button.pill-record").GetAttribute("aria-describedby");
        describedBy.ShouldNotBeNullOrEmpty();
        cut.Find("[role=tooltip]").Id.ShouldBe(describedBy);
    }

    [Fact]
    public void RecordAttempt_WhenTapped_OpensTooltip()
    {
        // Arrange
        IRenderedComponent<AttemptPill> cut = _context.Render<AttemptPill>(
            p => p.Add(c => c.Attempt, CreateRecordAttempt(["Opinn flokkur"], [])));

        // Act
        cut.Find("button.pill-record").Click();

        // Assert
        cut.Find("button.pill-record").GetAttribute("aria-expanded").ShouldBe("true");
        cut.Find("[role=tooltip]").ClassList.ShouldContain("tip-open");
    }

    [Fact]
    public void RecordAttempt_WhenTappedTwice_ClosesTooltip()
    {
        // Arrange
        IRenderedComponent<AttemptPill> cut = _context.Render<AttemptPill>(
            p => p.Add(c => c.Attempt, CreateRecordAttempt(["Opinn flokkur"], [])));
        cut.Find("button.pill-record").Click();

        // Act
        cut.Find("button.pill-record").Click();

        // Assert
        cut.Find("button.pill-record").GetAttribute("aria-expanded").ShouldBe("false");
        cut.Find("[role=tooltip]").ClassList.ShouldContain("tip-closed");
    }

    [Fact]
    public void RecordAttempt_WhenEscapePressed_ClosesTooltip()
    {
        // Arrange
        IRenderedComponent<AttemptPill> cut = _context.Render<AttemptPill>(
            p => p.Add(c => c.Attempt, CreateRecordAttempt(["Opinn flokkur"], [])));
        cut.Find("button.pill-record").Click();

        // Act
        cut.Find("button.pill-record").KeyDown(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = "Escape" });

        // Assert
        cut.Find("[role=tooltip]").ClassList.ShouldContain("tip-closed");
    }

    [Fact]
    public void RecordAttempt_WhenBlurred_ReturnsTooltipToHoverAndFocusControl()
    {
        // Arrange
        IRenderedComponent<AttemptPill> cut = _context.Render<AttemptPill>(
            p => p.Add(c => c.Attempt, CreateRecordAttempt(["Opinn flokkur"], [])));
        cut.Find("button.pill-record").Click();

        // Act
        cut.Find("button.pill-record").Blur();

        // Assert
        AngleSharp.Dom.IElement tip = cut.Find("[role=tooltip]");
        tip.ClassList.ShouldNotContain("tip-open");
        tip.ClassList.ShouldNotContain("tip-closed");
    }

    [Fact]
    public void ClickableRecordAttempt_WhenClicked_InvokesOnClickAndKeepsTooltipOnHoverAndFocus()
    {
        // Arrange
        bool clicked = false;
        IRenderedComponent<AttemptPill> cut = _context.Render<AttemptPill>(
            p => p.Add(c => c.Attempt, CreateRecordAttempt(["Opinn flokkur"], []))
                  .Add(c => c.OnClick, () => clicked = true));

        // Act
        cut.Find("button.pill-clickable").Click();

        // Assert
        clicked.ShouldBeTrue();
        AngleSharp.Dom.IElement tip = cut.Find("[role=tooltip]");
        tip.ClassList.ShouldNotContain("tip-open");
        tip.TextContent.ShouldBe("Met: Opinn flokkur");
    }

    [Fact]
    public void FailedAttemptWithRecordCategories_IsNotGold()
    {
        // Arrange
        MeetAttempt attempt = new MeetAttempt(Discipline.Squat, 1, 200.5m, false) { RecordAgeCategories = ["Opinn flokkur"] };

        // Act
        IRenderedComponent<AttemptPill> cut = _context.Render<AttemptPill>(
            p => p.Add(c => c.Attempt, attempt));

        // Assert
        cut.FindAll(".pill-record").Count.ShouldBe(0);
        cut.FindAll("[role=tooltip]").Count.ShouldBe(0);
    }

    [Fact]
    public void GoodNonRecordAttempt_HasPillGoodNotPillRecord()
    {
        // Arrange
        MeetAttempt attempt = CreateAttempt(weight: 200.5m, isGood: true);

        // Act
        IRenderedComponent<AttemptPill> cut = _context.Render<AttemptPill>(
            p => p.Add(c => c.Attempt, attempt));

        // Assert
        cut.FindAll(".pill-good").Count.ShouldBe(1);
        cut.FindAll(".pill-record").Count.ShouldBe(0);
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    private static MeetAttempt CreateAttempt(decimal weight, bool isGood)
    {
        return new MeetAttempt(Discipline.Squat, 1, weight, isGood);
    }

    private static MeetAttempt CreateRecordAttempt(string[] recordAgeCategories, string[] singleLiftRecordAgeCategories)
    {
        return new MeetAttempt(Discipline.Squat, 1, 200.5m, true)
        {
            RecordAgeCategories = recordAgeCategories,
            SingleLiftRecordAgeCategories = singleLiftRecordAgeCategories,
        };
    }
}
