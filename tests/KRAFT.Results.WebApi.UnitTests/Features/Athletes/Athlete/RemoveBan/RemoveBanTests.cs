using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Athletes;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.UnitTests.Builders;
using KRAFT.Results.WebApi.ValueObjects;

using Shouldly;

namespace KRAFT.Results.WebApi.UnitTests.Features.Athletes.Athlete.RemoveBan;

public sealed class RemoveBanTests
{
    private readonly User _modifier = new UserBuilder().Build();

    [Fact]
    public void WhenBanRemoved_RaisesAnEventForItsPeriod()
    {
        // Arrange
        WebApi.Features.Athletes.Athlete athlete = CreateAthlete();

        // Act
        Result result = athlete.RemoveBan(_modifier, 0);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        athlete.Bans.ShouldBeEmpty();
        athlete.ModifiedBy.ShouldBe(_modifier.Username);
        athlete.DomainEvents.OfType<BansChangedEvent>().ShouldBe([
            new BansChangedEvent(athlete.AthleteId, new DateOnly(2025, 1, 1), new DateOnly(2025, 12, 31)),
        ]);
    }

    [Fact]
    public void WhenTheBanIsUnknown_ReturnsNotFoundAndKeepsTheBans()
    {
        // Arrange
        WebApi.Features.Athletes.Athlete athlete = CreateAthlete();

        // Act
        Result result = athlete.RemoveBan(_modifier, 1);

        // Assert
        result.Error.ShouldBe(BanErrors.NotFound);
        athlete.Bans.Count.ShouldBe(1);
        athlete.DomainEvents.OfType<BansChangedEvent>().ShouldBeEmpty();
    }

    private static WebApi.Features.Athletes.Athlete CreateAthlete()
    {
        WebApi.Features.Athletes.Athlete athlete = WebApi.Features.Athletes.Athlete.Create(
            new UserBuilder().Build(), "John", "Doe", "m", Country.Iceland, null, new ClubBuilder().Build(), new DateOnly(2020, 1, 1)).FromResult();
        athlete.Bans.Add(new BanBuilder().Build());
        return athlete;
    }
}
