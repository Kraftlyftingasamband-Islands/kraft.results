using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Athletes;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.UnitTests.Builders;
using KRAFT.Results.WebApi.ValueObjects;

using Shouldly;

namespace KRAFT.Results.WebApi.UnitTests.Features.Athletes.Athlete.CorrectBan;

public sealed class CorrectBanTests
{
    private static readonly DateOnly From = new(2025, 1, 1);
    private static readonly DateOnly To = new(2025, 12, 31);

    private readonly User _modifier = new UserBuilder().Build();

    [Fact]
    public void WhenThePeriodChanges_RaisesAnEventForTheOldAndTheNewPeriod()
    {
        // Arrange
        WebApi.Features.Athletes.Athlete athlete = CreateAthlete(new BanBuilder().Build());

        // Act
        Result result = athlete.CorrectBan(_modifier, 0, new DateOnly(2026, 1, 1), new DateOnly(2026, 2, 1));

        // Assert
        result.IsSuccess.ShouldBeTrue();
        athlete.ModifiedBy.ShouldBe(_modifier.Username);
        athlete.DomainEvents.OfType<BansChangedEvent>().ShouldBe([
            new BansChangedEvent(athlete.AthleteId, From, To),
            new BansChangedEvent(athlete.AthleteId, new DateOnly(2026, 1, 1), new DateOnly(2026, 2, 1)),
        ]);
    }

    [Fact]
    public void WhenThePeriodIsUnchanged_RaisesOneEvent()
    {
        // Arrange
        WebApi.Features.Athletes.Athlete athlete = CreateAthlete(new BanBuilder().Build());

        // Act
        Result result = athlete.CorrectBan(_modifier, 0, From, To);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        athlete.DomainEvents.OfType<BansChangedEvent>().ShouldBe([new BansChangedEvent(athlete.AthleteId, From, To)]);
    }

    [Fact]
    public void WhenTheBanIsUnknown_ReturnsNotFound()
    {
        // Arrange
        WebApi.Features.Athletes.Athlete athlete = CreateAthlete(new BanBuilder().Build());

        // Act
        Result result = athlete.CorrectBan(_modifier, 1, To, From);

        // Assert
        result.Error.ShouldBe(BanErrors.NotFound);
    }

    [Fact]
    public void WhenAnotherBanHasThePeriod_ReturnsDuplicateAndKeepsThePeriod()
    {
        // Arrange
        Ban ban = new BanBuilder().Build();
        WebApi.Features.Athletes.Athlete athlete = CreateAthlete(ban);
        athlete.Bans.Add(new BanBuilder().WithToDate(new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)).Build());

        // Act
        Result result = athlete.CorrectBan(_modifier, 0, From, new DateOnly(2026, 1, 1));

        // Assert
        result.Error.ShouldBe(BanErrors.Duplicate);
        ban.To.ShouldBe(To);
        athlete.DomainEvents.OfType<BansChangedEvent>().ShouldBeEmpty();
    }

    private static WebApi.Features.Athletes.Athlete CreateAthlete(Ban ban)
    {
        WebApi.Features.Athletes.Athlete athlete = WebApi.Features.Athletes.Athlete.Create(
            new UserBuilder().Build(), "John", "Doe", "m", Country.Iceland, null, new ClubBuilder().Build(), new DateOnly(2020, 1, 1)).FromResult();
        athlete.Bans.Add(ban);
        return athlete;
    }
}
