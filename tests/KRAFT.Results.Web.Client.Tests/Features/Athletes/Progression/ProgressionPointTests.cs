using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Web.Client.Features.Athletes.Components.Progression;
using KRAFT.Results.Web.Client.Tests.Features.Athletes.Career;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Athletes.Progression;

public sealed class ProgressionPointTests
{
    [Fact]
    public void Series_KeepsValidPowerliftingMeetsOfTheSelectedEquipmentOldestFirst()
    {
        // Arrange
        List<AthleteParticipation> participations =
        [
            CareerTestData.Participation(meet: "Seinna", date: new DateOnly(2025, 1, 1)),
            CareerTestData.Participation(meet: "Búnaður", date: new DateOnly(2024, 6, 1), isClassic: false),
            CareerTestData.Participation(meet: "Úr leik", date: new DateOnly(2024, 5, 1), isDisqualified: true),
            CareerTestData.Participation(meet: "Bekkur", date: new DateOnly(2024, 4, 1), meetType: Constants.Bench),
            CareerTestData.Participation(meet: "Sama dag A", date: new DateOnly(2023, 1, 1)),
            CareerTestData.Participation(meet: "Sama dag B", date: new DateOnly(2023, 1, 1)),
        ];

        // Act
        IReadOnlyList<ProgressionPoint> series = ProgressionPoint.Series(participations, isClassic: true);

        // Assert
        series.Select(p => p.Meet).ShouldBe(["Sama dag A", "Sama dag B", "Seinna"]);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(int.MaxValue)]
    public void Place_IsMissingForAnUnrankedResult(int rank)
    {
        // Act
        ProgressionPoint point = ProgressionPoint.Series([CareerTestData.Participation(rank: rank)], isClassic: true)[0];

        // Assert
        point.PlaceText.ShouldBeNull();
        point.IsFirstPlace.ShouldBeFalse();
    }
}
