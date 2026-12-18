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
    public void GoodRecordAttempt_HasPillRecordClassAndMetAriaLabel()
    {
        // Arrange
        MeetAttempt attempt = CreateAttempt(weight: 200.5m, isGood: true, isRecord: true);

        // Act
        IRenderedComponent<AttemptPill> cut = _context.Render<AttemptPill>(
            p => p.Add(c => c.Attempt, attempt));

        // Assert
        AngleSharp.Dom.IElement span = cut.Find("span.pill-record");
        span.GetAttribute("aria-label").ShouldBe($"{DisplayFormat.Weight(200.5m)} kg – Met");
        span.TextContent.ShouldContain(DisplayFormat.Weight(200.5m));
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

    private static MeetAttempt CreateAttempt(decimal weight, bool isGood, bool isRecord = false)
    {
        return new MeetAttempt(Discipline.Squat, 1, weight, isGood, isRecord);
    }
}
