using AngleSharp.Dom;

using Bunit;

using KRAFT.Results.Contracts.Rankings;
using KRAFT.Results.Web.Client.Features.Rankings;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Rankings;

public sealed class RankingCardTests : IDisposable
{
    private readonly BunitContext _context = new();

    [Fact]
    public void ShowsAthleteLinkAndBodyWeightPill()
    {
        // Arrange
        RankingEntry entry = Entry(bodyWeight: 91.5m, points: 450.25m);

        // Act
        IRenderedComponent<RankingCard> cut = _context.Render<RankingCard>(p => p.Add(c => c.Entry, entry));

        // Assert
        IElement nameLink = cut.Find("a.esc-name");
        nameLink.GetAttribute("href").ShouldBe("/athletes/gunnar-gunnarsson");
        nameLink.TextContent.ShouldBe("Gunnar Gunnarsson");
        cut.Find(".esc-pill").TextContent.ShouldContain("91,50 kg");
        cut.Find(".esc-label").TextContent.ShouldBe("IPF stig");
    }

    [Fact]
    public void LeavesOutBodyWeightPill_WhenBodyWeightIsUnknown()
    {
        // Arrange
        RankingEntry entry = Entry(bodyWeight: null, points: 450.25m);

        // Act
        IRenderedComponent<RankingCard> cut = _context.Render<RankingCard>(p => p.Add(c => c.Entry, entry));

        // Assert
        cut.FindAll(".esc-pill").ShouldBeEmpty();
    }

    [Fact]
    public void LinksPointsToMeet_WhenPointsHaveValue()
    {
        // Arrange
        RankingEntry entry = Entry(bodyWeight: 91.5m, points: 450.25m);

        // Act
        IRenderedComponent<RankingCard> cut = _context.Render<RankingCard>(p => p.Add(c => c.Entry, entry));

        // Assert
        IElement valueLink = cut.Find("a.esc-value");
        valueLink.GetAttribute("href").ShouldBe("/meets/spring-2024");
        valueLink.GetAttribute("aria-label").ShouldBe("450,25 IPF stig, opna mót");
        valueLink.TextContent.Trim().ShouldBe("450,25");
    }

    [Fact]
    public void ShowsDash_WhenPointsAreMissing()
    {
        // Arrange
        RankingEntry entry = Entry(bodyWeight: 80m, points: null);

        // Act
        IRenderedComponent<RankingCard> cut = _context.Render<RankingCard>(p => p.Add(c => c.Entry, entry));

        // Assert
        IElement value = cut.Find("span.esc-value");
        value.TextContent.Trim().ShouldBe("-");
        value.GetAttribute("aria-label").ShouldBe("IPF stig ekki til");
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    private static RankingEntry Entry(decimal? bodyWeight, decimal? points) =>
        new(
            1,
            "Gunnar Gunnarsson",
            "gunnar-gunnarsson",
            null,
            "Ármann",
            1990,
            600m,
            bodyWeight,
            points,
            true,
            "spring-2024",
            "Vormót 2024",
            new DateOnly(2024, 4, 1));
}
