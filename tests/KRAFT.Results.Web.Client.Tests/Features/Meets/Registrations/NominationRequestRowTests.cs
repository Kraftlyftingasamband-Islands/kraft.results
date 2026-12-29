using AngleSharp.Dom;

using Bunit;

using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.Web.Client.Features.Meets.Registrations;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Meets.Registrations;

public sealed class NominationRequestRowTests : IDisposable
{
    private readonly BunitContext _context = new();

    [Fact]
    public void DisablesAgeCategory_WhenOneIsOffered()
    {
        // Act
        IRenderedComponent<NominationRequestRow> cut = Render([Junior()]);

        // Assert
        IElement age = cut.Find("select[aria-label=Aldursflokkur]");
        age.HasAttribute("disabled").ShouldBeTrue();
        age.ClassList.ShouldContain("select-locked");
        age.QuerySelectorAll("option").Select(o => o.TextContent).ShouldBe(["Unglingaflokkur"]);
    }

    [Fact]
    public void KeepsAgeCategoryEnabled_WhenSeveralAreOffered()
    {
        // Act
        IRenderedComponent<NominationRequestRow> cut = Render([Junior(), new("open", "Opinn flokkur", [new(3, "63")])]);

        // Assert
        IElement age = cut.Find("select[aria-label=Aldursflokkur]");
        age.HasAttribute("disabled").ShouldBeFalse();
        age.ClassList.ShouldNotContain("select-locked");
    }

    [Fact]
    public void DisablesBothSelectsAndBothButtons_WhileBusy()
    {
        // Act
        IRenderedComponent<NominationRequestRow> cut = _context.Render<NominationRequestRow>(p => p
            .Add(r => r.Request, new NominationRequestItem(5, "meet", "Tinna Þórsdóttir", "1996", "junior", 3, [Junior(), new("open", "Opinn flokkur", [new(3, "63")])]))
            .Add(r => r.IsBusy, true));

        // Assert
        cut.FindAll("select, button").Count.ShouldBe(4);
        cut.FindAll("select, button").ShouldAllBe(c => c.HasAttribute("disabled"));
    }

    public void Dispose() => _context.Dispose();

    private static NominationAgeCategoryOption Junior() => new("junior", "Unglingaflokkur", [new(3, "63")]);

    private IRenderedComponent<NominationRequestRow> Render(IReadOnlyList<NominationAgeCategoryOption> options) =>
        _context.Render<NominationRequestRow>(p => p.Add(r => r.Request, new NominationRequestItem(
            5, "meet", "Tinna Þórsdóttir", "1996", "junior", 3, options)));
}
