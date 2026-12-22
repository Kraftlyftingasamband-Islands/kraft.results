using Bunit;

using KRAFT.Results.Contracts.Records;
using KRAFT.Results.Web.Client.Features.Records.History;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Records.History;

public sealed class RecordCurrentCardTests : IDisposable
{
    private static readonly DateOnly Today = new(2026, 12, 22);

    private readonly BunitContext _context = new();

    [Fact]
    public void ShowsWeightHolderMeetDateAndBodyWeight()
    {
        // Act
        IRenderedComponent<RecordCurrentCard> cut = Render(Lifter(), isCurrentEra: true);

        // Assert
        cut.Find(".record-current-weight").TextContent.ShouldBe("728,0kg");
        cut.Find(".record-current-holder a").GetAttribute("href").ShouldBe("/athletes/fridbjorn-hlynsson");
        cut.Find(".record-current-holder a").TextContent.ShouldBe("Friðbjörn Hlynsson");
        cut.Find(".record-current-meet a").GetAttribute("href").ShouldBe("/meets/im-2024");
        cut.Find(".record-current-date").TextContent.Trim().ShouldBe("26.10.2024, líkamsþyngd 82,89 kg");
    }

    [Fact]
    public void ShowsHowLongTheRecordHasStood_InTheCurrentEra()
    {
        // Act
        IRenderedComponent<RecordCurrentCard> cut = Render(Lifter(), isCurrentEra: true);

        // Assert
        cut.Find(".record-current-label").TextContent.ShouldBe("Gildandi Íslandsmet");
        cut.Find(".record-current-stood").TextContent.ShouldBe("Metið hefur staðið í 2 ár og 1 mánuð");
    }

    [Fact]
    public void ShowsEraRecord_WithoutDuration_InAnOlderEra()
    {
        // Act
        IRenderedComponent<RecordCurrentCard> cut = Render(Lifter(), isCurrentEra: false);

        // Assert
        cut.Find(".record-current-label").TextContent.ShouldBe("Met tímabilsins");
        cut.FindAll(".record-current-stood").ShouldBeEmpty();
    }

    [Fact]
    public void ShowsIcelandicStandard_WithoutDuration_ForStandardWithoutLifter()
    {
        // Arrange
        RecordHistoryEntry standard = new(new DateOnly(2014, 1, 1), null, null, 605m, null, null, null, true, true, null);

        // Act
        IRenderedComponent<RecordCurrentCard> cut = Render(standard, isCurrentEra: true);

        // Assert
        cut.Find(".record-current-holder").TextContent.Trim().ShouldBe("Íslenski staðallinn");
        cut.FindAll(".record-current-holder a").ShouldBeEmpty();
        cut.FindAll(".record-current-meet").ShouldBeEmpty();
        cut.FindAll(".record-current-stood").ShouldBeEmpty();
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    private static RecordHistoryEntry Lifter() =>
        new(new DateOnly(2024, 10, 26), "Friðbjörn Hlynsson", "fridbjorn-hlynsson", 728m, 82.89m, "ÍM 2024", "im-2024", true, false, 9m);

    private IRenderedComponent<RecordCurrentCard> Render(RecordHistoryEntry current, bool isCurrentEra) =>
        _context.Render<RecordCurrentCard>(parameters => parameters
            .Add(p => p.Current, current)
            .Add(p => p.IsCurrentEra, isCurrentEra)
            .Add(p => p.Today, Today));
}
