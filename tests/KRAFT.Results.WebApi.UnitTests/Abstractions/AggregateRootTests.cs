using KRAFT.Results.WebApi.Features.Athletes;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.UnitTests.Builders;
using KRAFT.Results.WebApi.ValueObjects;

using Shouldly;

namespace KRAFT.Results.WebApi.UnitTests.Abstractions;

public sealed class AggregateRootTests
{
    [Fact]
    public void ClearDomainEvents_EmptiesEventList()
    {
        // Arrange
        User creator = new UserBuilder().Build();
        Country country = Country.Iceland;
        Athlete athlete = Athlete.Create(creator, "John", "Doe", "m", country, null, new ClubBuilder().Build(), new DateOnly(2020, 1, 1)).FromResult();
        athlete.DomainEvents.ShouldNotBeEmpty();

        // Act
        athlete.ClearDomainEvents();

        // Assert
        athlete.DomainEvents.ShouldBeEmpty();
    }
}
