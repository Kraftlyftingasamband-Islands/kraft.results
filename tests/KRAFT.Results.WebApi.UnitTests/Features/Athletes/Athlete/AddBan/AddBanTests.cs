using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Athletes;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.UnitTests.Builders;
using KRAFT.Results.WebApi.ValueObjects;

using Shouldly;

namespace KRAFT.Results.WebApi.UnitTests.Features.Athletes.Athlete.AddBan;

public sealed class AddBanTests
{
    private static readonly DateOnly From = new(2025, 1, 1);
    private static readonly DateOnly To = new(2025, 12, 31);

    private readonly User _modifier = new UserBuilder().Build();

    [Fact]
    public void WhenBanAdded_AddsBanToBansCollection()
    {
        // Arrange
        WebApi.Features.Athletes.Athlete athlete = CreateAthlete();

        // Act
        Result<Ban> result = athlete.AddBan(_modifier, From, To);

        // Assert
        athlete.Bans.ShouldBe([result.FromResult()]);
        athlete.ModifiedBy.ShouldBe(_modifier.Username);
        athlete.ModifiedOn.ShouldNotBe(default);
    }

    [Fact]
    public void WhenBanAdded_RaisesBansChangedEvent()
    {
        // Arrange
        WebApi.Features.Athletes.Athlete athlete = CreateAthlete();

        // Act
        athlete.AddBan(_modifier, From, To);

        // Assert
        athlete.DomainEvents.OfType<BansChangedEvent>().ShouldBe([new BansChangedEvent(athlete.AthleteId, From, To)]);
    }

    [Fact]
    public void WhenThePeriodIsAlreadyBanned_ReturnsFailureAndAddsNothing()
    {
        // Arrange
        WebApi.Features.Athletes.Athlete athlete = CreateAthlete();
        athlete.AddBan(_modifier, From, To);

        // Act
        Result<Ban> result = athlete.AddBan(_modifier, From, To);

        // Assert
        result.Error.ShouldBe(BanErrors.Duplicate);
        athlete.Bans.Count.ShouldBe(1);
        athlete.DomainEvents.OfType<BansChangedEvent>().Count().ShouldBe(1);
    }

    private static WebApi.Features.Athletes.Athlete CreateAthlete()
    {
        User creator = new UserBuilder().Build();
        Country country = Country.Iceland;
        return WebApi.Features.Athletes.Athlete.Create(
            creator, "John", "Doe", "m", country, null, new ClubBuilder().Build(), new DateOnly(2020, 1, 1)).FromResult();
    }
}
