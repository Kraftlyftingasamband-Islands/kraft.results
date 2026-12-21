using Bunit;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Web.Client.Features.Athletes.Components;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Athletes;

public sealed class AthleteParticipationCardTests : IDisposable
{
    private readonly BunitContext _context = new();

    [Fact]
    public void ShowsMedalBadge_ForTopThreeRanks()
    {
        // Arrange & Act
        IRenderedComponent<AthleteParticipationCard> cut1 = _context.Render<AthleteParticipationCard>(
            p => p.Add(c => c.Participation, MakeParticipation(rank: 1))
                  .Add(c => c.MeetType, Constants.Powerlifting)
                  .Add(c => c.ShowIpfPoints, true));

        IRenderedComponent<AthleteParticipationCard> cut2 = _context.Render<AthleteParticipationCard>(
            p => p.Add(c => c.Participation, MakeParticipation(rank: 2))
                  .Add(c => c.MeetType, Constants.Powerlifting)
                  .Add(c => c.ShowIpfPoints, true));

        // Assert
        cut1.Find(".ap-rank").TextContent.Trim().ShouldBe("1");
        cut2.Find(".ap-rank").TextContent.Trim().ShouldBe("2");
        cut1.Find(".ap-rank .medal-badge--gold").ShouldNotBeNull();
        cut2.Find(".ap-rank .medal-badge--silver").ShouldNotBeNull();
    }

    [Fact]
    public void ShowsDash_WhenDisqualified()
    {
        // Arrange & Act
        IRenderedComponent<AthleteParticipationCard> cut = _context.Render<AthleteParticipationCard>(
            p => p.Add(c => c.Participation, MakeParticipation(rank: 1, isDisqualified: true))
                  .Add(c => c.MeetType, Constants.Powerlifting)
                  .Add(c => c.ShowIpfPoints, true));

        // Assert
        cut.Find(".ap-rank").TextContent.Trim().ShouldBe("\u2013");
    }

    [Fact]
    public void HidesLiftsRow_WhenDisqualified()
    {
        // Arrange & Act
        IRenderedComponent<AthleteParticipationCard> cut = _context.Render<AthleteParticipationCard>(
            p => p.Add(c => c.Participation, MakeParticipation(isDisqualified: true))
                  .Add(c => c.MeetType, Constants.Powerlifting)
                  .Add(c => c.ShowIpfPoints, true));

        // Assert
        cut.FindAll(".ap-lifts").Count.ShouldBe(0);
    }

    [Fact]
    public void ShowsAllFourPills_ForPowerlifting()
    {
        // Arrange & Act
        IRenderedComponent<AthleteParticipationCard> cut = _context.Render<AthleteParticipationCard>(
            p => p.Add(c => c.Participation, MakeParticipation())
                  .Add(c => c.MeetType, Constants.Powerlifting)
                  .Add(c => c.ShowIpfPoints, true));

        // Assert
        cut.FindAll(".ap-lift-pill").Count.ShouldBe(4);
    }

    [Fact]
    public void WhenRendered_MetaLineFormatsBodyWeightAsTwoDecimals()
    {
        // Arrange & Act
        IRenderedComponent<AthleteParticipationCard> cut = _context.Render<AthleteParticipationCard>(
            p => p.Add(c => c.Participation, MakeParticipation())
                  .Add(c => c.MeetType, Constants.Powerlifting)
                  .Add(c => c.ShowIpfPoints, false));

        // Assert
        cut.Find(".ap-meta").TextContent.ShouldContain("82,50 kg");
    }

    [Fact]
    public void WhenRendered_MetaLineFormatsDateAsIcelandic()
    {
        // Arrange & Act
        IRenderedComponent<AthleteParticipationCard> cut = _context.Render<AthleteParticipationCard>(
            p => p.Add(c => c.Participation, MakeParticipation())
                  .Add(c => c.MeetType, Constants.Powerlifting)
                  .Add(c => c.ShowIpfPoints, false));

        // Assert
        cut.Find(".ap-meta").TextContent.ShouldContain("15.03.2024");
    }

    [Fact]
    public void WhenShowIpfPoints_MetaLineFormatsPointsAsTwoDecimals()
    {
        // Arrange & Act
        IRenderedComponent<AthleteParticipationCard> cut = _context.Render<AthleteParticipationCard>(
            p => p.Add(c => c.Participation, MakeParticipation(ipfPoints: 412.34m))
                  .Add(c => c.MeetType, Constants.Powerlifting)
                  .Add(c => c.ShowIpfPoints, true));

        // Assert
        cut.Find(".ap-meta").TextContent.ShouldContain("412,34");
    }

    [Fact]
    public void WhenShowWeights_FormatsWeightWithOneDecimalAndComma()
    {
        // Arrange & Act
        IRenderedComponent<AthleteParticipationCard> cut = _context.Render<AthleteParticipationCard>(
            p => p.Add(c => c.Participation, MakeParticipation(squat: 245.0m))
                  .Add(c => c.MeetType, Constants.Powerlifting)
                  .Add(c => c.ShowIpfPoints, false));

        // Assert
        IReadOnlyList<AngleSharp.Dom.IElement> values = cut.FindAll(".ap-lift-val");
        values[0].TextContent.ShouldBe("245,0");
    }

    [Fact]
    public void ShowsOneBenchPill_ForBenchMeet()
    {
        // Arrange
        AthleteParticipation benchParticipation = new(
            Date: new DateOnly(2024, 3, 15),
            Meet: "Bekkpressumot",
            MeetSlug: "bench-meet",
            MeetType: Constants.Bench,
            Club: null,
            ClubSlug: null,
            Rank: 1,
            WeightCategory: "83",
            BodyWeight: 82.50m,
            Squat: 0,
            Benchpress: 147.5m,
            Deadlift: 0,
            Total: 0,
            Wilks: 0,
            IpfPoints: 100.0m,
            IsDisqualified: false,
            IsClassic: true,
            CurrentRecordDisciplines: []);

        // Act
        IRenderedComponent<AthleteParticipationCard> cut = _context.Render<AthleteParticipationCard>(
            p => p.Add(c => c.Participation, benchParticipation)
                  .Add(c => c.MeetType, Constants.Bench)
                  .Add(c => c.ShowIpfPoints, true));

        // Assert
        cut.FindAll(".ap-lift-pill").Count.ShouldBe(1);
    }

    public void Dispose() => _context.Dispose();

    private static AthleteParticipation MakeParticipation(
        int rank = 1,
        bool isDisqualified = false,
        decimal squat = 245.0m,
        decimal bench = 147.5m,
        decimal deadlift = 310.0m,
        decimal total = 702.5m,
        decimal? ipfPoints = 412.34m,
        string? club = null,
        string? clubSlug = null) =>
        new(
            Date: new DateOnly(2024, 3, 15),
            Meet: "Islandsmot 2024",
            MeetSlug: "islandsm-t-2024",
            MeetType: Constants.Powerlifting,
            Club: club,
            ClubSlug: clubSlug,
            Rank: rank,
            WeightCategory: "83",
            BodyWeight: 82.50m,
            Squat: squat,
            Benchpress: bench,
            Deadlift: deadlift,
            Total: total,
            Wilks: 0,
            IpfPoints: ipfPoints,
            IsDisqualified: isDisqualified,
            IsClassic: true,
            CurrentRecordDisciplines: []);
}
