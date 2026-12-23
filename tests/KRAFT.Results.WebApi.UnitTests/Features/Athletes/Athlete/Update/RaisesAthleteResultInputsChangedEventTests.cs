using KRAFT.Results.WebApi.Features.Athletes;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.UnitTests.Builders;
using KRAFT.Results.WebApi.UnitTests.Helpers;
using KRAFT.Results.WebApi.ValueObjects;

using Shouldly;

namespace KRAFT.Results.WebApi.UnitTests.Features.Athletes.Athlete.Update;

public sealed class RaisesAthleteResultInputsChangedEventTests
{
    private static readonly DateOnly DateOfBirth = new(1990, 1, 1);

    [Fact]
    public void RaisesEventWithAthleteId_WhenDateOfBirthChanges()
    {
        // Arrange
        User user = new UserBuilder().Build();
        WebApi.Features.Athletes.Athlete athlete = CreateAthlete(user);
        ParticipationTestHelper.SetProperty(athlete, nameof(WebApi.Features.Athletes.Athlete.AthleteId), 7);

        // Act
        athlete.Update(user, "John", "Doe", "m", Country.Iceland, DateOfBirth.AddYears(-30), null);

        // Assert
        athlete.DomainEvents
            .OfType<AthleteResultInputsChangedEvent>()
            .ShouldHaveSingleItem()
            .AthleteId.ShouldBe(7);
    }

    [Fact]
    public void RaisesEvent_WhenDateOfBirthIsRemoved()
    {
        // Arrange
        User user = new UserBuilder().Build();
        WebApi.Features.Athletes.Athlete athlete = CreateAthlete(user);

        // Act
        athlete.Update(user, "John", "Doe", "m", Country.Iceland, null, null);

        // Assert
        athlete.DomainEvents.OfType<AthleteResultInputsChangedEvent>().ShouldHaveSingleItem();
    }

    [Fact]
    public void RaisesEvent_WhenCountryChanges()
    {
        // Arrange
        User user = new UserBuilder().Build();
        WebApi.Features.Athletes.Athlete athlete = CreateAthlete(user);

        // Act
        athlete.Update(user, "John", "Doe", "m", Country.Parse("NOR"), DateOfBirth, null);

        // Assert
        athlete.DomainEvents.OfType<AthleteResultInputsChangedEvent>().ShouldHaveSingleItem();
    }

    [Fact]
    public void RaisesEvent_WhenGenderChanges()
    {
        // Arrange
        User user = new UserBuilder().Build();
        WebApi.Features.Athletes.Athlete athlete = CreateAthlete(user);

        // Act
        athlete.Update(user, "John", "Doe", "f", Country.Iceland, DateOfBirth, null);

        // Assert
        athlete.DomainEvents.OfType<AthleteResultInputsChangedEvent>().ShouldHaveSingleItem();
    }

    [Fact]
    public void RaisesOneEvent_WhenSeveralResultInputsChange()
    {
        // Arrange
        User user = new UserBuilder().Build();
        WebApi.Features.Athletes.Athlete athlete = CreateAthlete(user);

        // Act
        athlete.Update(user, "John", "Doe", "f", Country.Parse("NOR"), DateOfBirth.AddYears(-30), null);

        // Assert
        athlete.DomainEvents.OfType<AthleteResultInputsChangedEvent>().ShouldHaveSingleItem();
    }

    [Fact]
    public void DoesNotRaiseEvent_WhenOnlyNameChanges()
    {
        // Arrange
        User user = new UserBuilder().Build();
        WebApi.Features.Athletes.Athlete athlete = CreateAthlete(user);

        // Act
        athlete.Update(user, "Jane", "Smith", "m", Country.Parse("ISL"), DateOfBirth, null);

        // Assert
        athlete.DomainEvents.OfType<AthleteResultInputsChangedEvent>().ShouldBeEmpty();
    }

    [Fact]
    public void DoesNotRaiseEvent_WhenValidationFails()
    {
        // Arrange
        User user = new UserBuilder().Build();
        WebApi.Features.Athletes.Athlete athlete = CreateAthlete(user);

        // Act — empty first name fails validation
        athlete.Update(user, string.Empty, "Doe", "f", Country.Parse("NOR"), DateOfBirth.AddYears(-30), null);

        // Assert
        athlete.DomainEvents.OfType<AthleteResultInputsChangedEvent>().ShouldBeEmpty();
    }

    private static WebApi.Features.Athletes.Athlete CreateAthlete(User creator) =>
        WebApi.Features.Athletes.Athlete.Create(creator, "John", "Doe", "m", Country.Iceland, DateOfBirth, new ClubBuilder().Build()).FromResult();
}
