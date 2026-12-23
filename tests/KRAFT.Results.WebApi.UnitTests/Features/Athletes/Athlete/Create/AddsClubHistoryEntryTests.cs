using KRAFT.Results.WebApi.Features.Athletes.ClubHistory;
using KRAFT.Results.WebApi.Features.Clubs;
using KRAFT.Results.WebApi.UnitTests.Builders;
using KRAFT.Results.WebApi.ValueObjects;

using Shouldly;

namespace KRAFT.Results.WebApi.UnitTests.Features.Athletes.Athlete.Create;

public sealed class AddsClubHistoryEntryTests
{
    [Fact]
    public void AddsOneEntryForTheClubStartingOnTheGivenDate()
    {
        // Arrange
        Club club = new ClubBuilder().WithId(5).Build();

        // Act
        WebApi.Features.Athletes.Athlete athlete = WebApi.Features.Athletes.Athlete.Create(
            new UserBuilder().Build(), "John", "Doe", "m", Country.Iceland, null, club, new DateOnly(2026, 3, 14)).FromResult();

        // Assert
        ClubHistoryEntry entry = athlete.ClubHistory.ShouldHaveSingleItem();
        entry.ClubId.ShouldBe(5);
        entry.StartDate.ShouldBe(new DateOnly(2026, 3, 14));
        entry.IsEstimated.ShouldBeFalse();
        entry.HasBoardExemption.ShouldBeFalse();
    }
}
