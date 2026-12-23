using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Athletes;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.UnitTests.Builders;
using KRAFT.Results.WebApi.ValueObjects;

using Shouldly;

namespace KRAFT.Results.WebApi.UnitTests.Features.Athletes.Athlete.Create;

public sealed class RaisesAthleteCreatedEventTests
{
    [Fact]
    public void RaisesExactlyOneAthleteCreatedEvent()
    {
        // Arrange
        User creator = new UserBuilder().Build();
        Country country = Country.Iceland;

        // Act
        WebApi.Features.Athletes.Athlete athlete = WebApi.Features.Athletes.Athlete.Create(
            creator, "John", "Doe", "m", country, null, new ClubBuilder().Build(), new DateOnly(2020, 1, 1)).FromResult();

        // Assert
        athlete.DomainEvents.Count.ShouldBe(1);
        IDomainEvent domainEvent = athlete.DomainEvents.ShouldHaveSingleItem();
        AthleteCreatedEvent createdEvent = domainEvent.ShouldBeOfType<AthleteCreatedEvent>();
        createdEvent.Athlete.ShouldBeSameAs(athlete);
    }
}
