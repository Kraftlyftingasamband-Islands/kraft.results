using Bunit;

using KRAFT.Results.Contracts.Dashboard;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Web.Client.Features.Dashboard;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Dashboard;

public sealed class DashboardSpotlightCardTests : IDisposable
{
    private readonly BunitContext _context = new();

    [Fact]
    public void WhenRendered_ShowsHeaderWithMetaAndResultsLink()
    {
        IRenderedComponent<DashboardSpotlightCard> cut = Render(MakeSpotlight());

        cut.Find("h2").TextContent.ShouldBe("Evrópumót");
        cut.Markup.ShouldContain("Síðasta mót");
        cut.Find(".spot-meta").TextContent.ShouldBe("29.11.2026 · Slóvakía · 12 keppendur");
        cut.Find("a.spot-cta").GetAttribute("href").ShouldBe("/meets/evropumot");
    }

    [Fact]
    public void WhenBothBestLiftersPresent_RendersTwoCells()
    {
        IRenderedComponent<DashboardSpotlightCard> cut = Render(MakeSpotlight(women: MakeLifter("Signý", "signy"), men: MakeLifter("Benony", "benony")));

        cut.FindAll(".best-cell").Count.ShouldBe(2);
        cut.Markup.ShouldContain("Stigahæst");
        cut.Markup.ShouldContain("Stigahæstur");
        cut.Find("a.best-name[href='/athletes/signy']").TextContent.ShouldBe("Signý");
        cut.Markup.ShouldContain("89,50");
        cut.Markup.ShouldContain("IPF stig");
    }

    [Fact]
    public void WhenOnlyOneBestLifter_RendersOneCell()
    {
        IRenderedComponent<DashboardSpotlightCard> cut = Render(MakeSpotlight(men: MakeLifter("Benony", "benony")));

        cut.FindAll(".best-cell").Count.ShouldBe(1);
        cut.Markup.ShouldContain("Stigahæstur");
    }

    [Fact]
    public void WhenNoBestLifters_OmitsBestBlock()
    {
        IRenderedComponent<DashboardSpotlightCard> cut = Render(MakeSpotlight());

        cut.FindAll(".best").Count.ShouldBe(0);
    }

    [Fact]
    public void WhenRecordHoldersPresent_ListsHoldersWithLiftPills()
    {
        DashboardRecordHolder holder = new("Svanur", "svanur", ["Hnébeygja", "Samtala"]);

        IRenderedComponent<DashboardSpotlightCard> cut = Render(MakeSpotlight(count: 1, holders: [holder]));

        cut.Find("h3").TextContent.ShouldBe("1 keppendur settu met");
        cut.Find(".holder a").GetAttribute("href").ShouldBe("/athletes/svanur");
        cut.FindAll(".holder .esc-pill").Select(p => p.TextContent).ShouldBe(["Hnébeygja", "Samtala"]);
        cut.FindAll("a.more").Count.ShouldBe(0);
    }

    [Fact]
    public void WhenMoreHoldersThanListed_RendersMoreLinkToMeetWithRecordsFilter()
    {
        DashboardRecordHolder[] holders = [.. Enumerable.Range(0, 3).Select(i => new DashboardRecordHolder($"A{i}", $"a{i}", ["Samtala"]))];

        IRenderedComponent<DashboardSpotlightCard> cut = Render(MakeSpotlight(count: 4, holders: holders));

        AngleSharp.Dom.IElement more = cut.Find("a.more");
        more.TextContent.ShouldBe("+1 í viðbót");
        more.GetAttribute("href").ShouldBe("/meets/evropumot?records=true");
    }

    [Fact]
    public void WhenNoRecords_OmitsRecordsSection()
    {
        IRenderedComponent<DashboardSpotlightCard> cut = Render(MakeSpotlight());

        cut.FindAll(".records").Count.ShouldBe(0);
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    private static DashboardBestLifter MakeLifter(string name, string slug) =>
        new(name, slug, "76", "Unglingaflokkur", 89.5m);

    private static DashboardSpotlight MakeSpotlight(
        DashboardBestLifter? women = null,
        DashboardBestLifter? men = null,
        int count = 0,
        IReadOnlyList<DashboardRecordHolder>? holders = null) =>
        new(
            new MeetSummary("evropumot", "Evrópumót", "Slóvakía", new DateOnly(2026, 11, 29), null, "Kraftlyftingar", "Kraftlyftingar", true, true, false, false, 12, MeetAgeGroups.None, false, false),
            men,
            women,
            count,
            holders ?? []);

    private IRenderedComponent<DashboardSpotlightCard> Render(DashboardSpotlight spotlight) =>
        _context.Render<DashboardSpotlightCard>(p => p.Add(c => c.Spotlight, spotlight));
}
