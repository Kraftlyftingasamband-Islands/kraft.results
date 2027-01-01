using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Web.Client.Components.Cards;
using KRAFT.Results.Web.Client.Features.Athletes.Components.Career;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Athletes.Career;

public sealed class CareerRowTests
{
    private const string Dash = "–";
    private const string BenchSingle = $"{Constants.Bench} ({Constants.SingeLift})";
    private const string DeadliftSingle = $"{Constants.Deadlift} ({Constants.SingeLift})";

    [Fact]
    public void FormatsLiftsWithOneDecimalAndPointsWithTwo()
    {
        // Arrange
        AthleteParticipation participation = CareerTestData.Participation(squat: 245m, ipfPoints: 412.34m);

        // Act
        CareerRow row = CareerRow.From(participation);

        // Assert
        row.Squat.Text.ShouldBe("245,0");
        row.Bench.Text.ShouldBe("147,5");
        row.Deadlift.Text.ShouldBe("310,0");
        row.Total.Text.ShouldBe("702,5");
        row.Points.ShouldBe("412,34");
    }

    [Fact]
    public void DateParts_ComeFromDayMonthAndYear()
    {
        // Arrange
        AthleteParticipation participation = CareerTestData.Participation(date: new DateOnly(2026, 10, 7));

        // Act
        CareerRow row = CareerRow.From(participation);

        // Assert
        row.Day.ShouldBe("7");
        row.Month.ShouldBe("okt.");
        row.Year.ShouldBe("2026");
        row.IsoDate.ShouldBe("2026-10-07");
    }

    [Theory]
    [InlineData(1, "1", 1)]
    [InlineData(2, "2", 2)]
    [InlineData(3, "3", 3)]
    [InlineData(4, "4", null)]
    public void Rank_ShowsNumberAndMedalForTopThree(int rank, string expectedText, int? expectedMedal)
    {
        // Arrange
        AthleteParticipation participation = CareerTestData.Participation(rank: rank);

        // Act
        CareerRow row = CareerRow.From(participation);

        // Assert
        row.Rank.ShouldBe(expectedText);
        row.Medal.ShouldBe(expectedMedal);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(int.MaxValue)]
    [InlineData(int.MaxValue - 1)]
    public void Rank_ShowsDashWithoutMedal_WhenRankIsNotAPlace(int rank)
    {
        // Arrange
        AthleteParticipation participation = CareerTestData.Participation(rank: rank);

        // Act
        CareerRow row = CareerRow.From(participation);

        // Assert
        row.Rank.ShouldBe(Dash);
        row.Medal.ShouldBeNull();
    }

    [Fact]
    public void Disqualified_ShowsDashForRankEveryLiftAndPoints()
    {
        // Arrange
        AthleteParticipation participation = CareerTestData.Participation(rank: 1, isDisqualified: true);

        // Act
        CareerRow row = CareerRow.From(participation);

        // Assert
        row.IsDisqualified.ShouldBeTrue();
        row.Rank.ShouldBe(Dash);
        row.Medal.ShouldBeNull();
        new[] { row.Squat.Text, row.Bench.Text, row.Deadlift.Text, row.Total.Text, row.Points }
            .ShouldAllBe(text => text == Dash);
    }

    [Fact]
    public void BenchOnlyMeet_ShowsBenchAndDashesTheRest()
    {
        // Arrange
        AthleteParticipation participation = CareerTestData.Participation(
            meetType: BenchSingle, squat: 0m, bench: 147.5m, deadlift: 0m, total: 147.5m);

        // Act
        CareerRow row = CareerRow.From(participation);

        // Assert
        new[] { row.Squat.Text, row.Bench.Text, row.Deadlift.Text, row.Total.Text }
            .ShouldBe([Dash, "147,5", Dash, Dash]);
    }

    [Fact]
    public void DeadliftOnlyMeet_ShowsDeadliftAndDashesTheRest()
    {
        // Arrange
        AthleteParticipation participation = CareerTestData.Participation(
            meetType: DeadliftSingle, squat: 0m, bench: 0m, deadlift: 250m, total: 250m);

        // Act
        CareerRow row = CareerRow.From(participation);

        // Assert
        new[] { row.Squat.Text, row.Bench.Text, row.Deadlift.Text, row.Total.Text }
            .ShouldBe([Dash, Dash, "250,0", Dash]);
    }

    [Fact]
    public void PushPullMeet_ShowsBenchDeadliftAndTotal()
    {
        // Arrange
        AthleteParticipation participation = CareerTestData.Participation(
            meetType: Constants.PushPull, squat: 0m, bench: 140m, deadlift: 250m, total: 390m);

        // Act
        CareerRow row = CareerRow.From(participation);

        // Assert
        new[] { row.Squat.Text, row.Bench.Text, row.Deadlift.Text, row.Total.Text }
            .ShouldBe([Dash, "140,0", "250,0", "390,0"]);
    }

    [Fact]
    public void ZeroLift_ShowsDash()
    {
        // Arrange
        AthleteParticipation participation = CareerTestData.Participation(squat: 0m);

        // Act
        CareerRow row = CareerRow.From(participation);

        // Assert
        row.Squat.Text.ShouldBe(Dash);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    public void Points_ShowDash_WhenMissingOrZero(int? points)
    {
        // Arrange
        AthleteParticipation participation = CareerTestData.Participation(ipfPoints: points);

        // Act
        CareerRow row = CareerRow.From(participation);

        // Assert
        row.Points.ShouldBe(Dash);
    }

    [Fact]
    public void RecordDisciplines_FlagMatchingLiftsAndTotal()
    {
        // Arrange
        AthleteParticipation participation = CareerTestData.Participation(
            recordDisciplines: [Discipline.None, Discipline.Deadlift]);

        // Act
        CareerRow row = CareerRow.From(participation);

        // Assert
        new[] { row.Squat.IsRecord, row.Bench.IsRecord, row.Deadlift.IsRecord, row.Total.IsRecord }
            .ShouldBe([false, false, true, true]);
        row.Deadlift.AccessibleText.ShouldBe("310,0, íslandsmet");
        row.Squat.AccessibleText.ShouldBe("245,0");
    }

    [Fact]
    public void ClassicEquipment_GetsClassicPill()
    {
        // Arrange
        AthleteParticipation participation = CareerTestData.Participation(isClassic: true);

        // Act
        CareerRow row = CareerRow.From(participation);

        // Assert
        row.EquipmentPill.ShouldBe(new MetaPill(PillKind.EquipmentClassic, "Klassískt"));
    }

    [Fact]
    public void EquippedEquipment_GetsEquippedPill()
    {
        // Arrange
        AthleteParticipation participation = CareerTestData.Participation(isClassic: false);

        // Act
        CareerRow row = CareerRow.From(participation);

        // Assert
        row.EquipmentPill.ShouldBe(new MetaPill(PillKind.EquipmentEquipped, "Með búnaði"));
    }

    [Fact]
    public void DetailLine_JoinsClassAgeCategoryAndBodyWeight()
    {
        // Arrange
        AthleteParticipation participation = CareerTestData.Participation(
            weightCategory: "-83", ageCategory: "Opinn flokkur", bodyWeight: 82.5m);

        // Act
        CareerRow row = CareerRow.From(participation);

        // Assert
        row.DetailLine.ShouldBe("-83 kg · Opinn flokkur · 82,50 kg");
    }

    [Fact]
    public void DetailLine_LeavesOutEmptyAgeCategory()
    {
        // Arrange
        AthleteParticipation participation = CareerTestData.Participation(
            weightCategory: "-83", ageCategory: string.Empty, bodyWeight: 82.5m);

        // Act
        CareerRow row = CareerRow.From(participation);

        // Assert
        row.DetailLine.ShouldBe("-83 kg · 82,50 kg");
    }

    [Fact]
    public void DetailLine_LeavesOutAWithheldBodyWeight()
    {
        // Arrange
        AthleteParticipation participation = CareerTestData.Participation(
            weightCategory: "-83", ageCategory: "Opinn flokkur", bodyWeight: null);

        // Act
        CareerRow row = CareerRow.From(participation);

        // Assert
        row.DetailLine.ShouldBe("-83 kg · Opinn flokkur");
    }

    [Fact]
    public void FromParticipations_SortsNewestMeetFirst()
    {
        // Arrange
        List<AthleteParticipation> participations =
        [
            CareerTestData.Participation(meet: "Eldra", date: new DateOnly(2023, 1, 1)),
            CareerTestData.Participation(meet: "Nýjast", date: new DateOnly(2025, 1, 1), meetType: BenchSingle),
            CareerTestData.Participation(meet: "Miðja", date: new DateOnly(2024, 1, 1)),
        ];

        // Act
        IReadOnlyList<CareerRow> rows = CareerRow.FromParticipations(participations);

        // Assert
        rows.Select(r => r.Meet).ShouldBe(["Nýjast", "Miðja", "Eldra"]);
    }
}
