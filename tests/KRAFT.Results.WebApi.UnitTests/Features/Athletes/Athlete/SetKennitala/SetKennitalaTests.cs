using KRAFT.Results.Contracts;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Athletes;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.UnitTests.Builders;
using KRAFT.Results.WebApi.ValueObjects;

using Shouldly;

namespace KRAFT.Results.WebApi.UnitTests.Features.Athletes.Athlete.SetKennitala;

public sealed class SetKennitalaTests
{
    private static readonly DateOnly DateOfBirth = new(1994, 3, 15);
    private static readonly Kennitala Matching = Kennitala.Create("150394-2389").FromResult();
    private static readonly Kennitala Other = Kennitala.Create("160394-2389").FromResult();

    [Fact]
    public void StoresKennitala_WhenDateOfBirthMatches()
    {
        // Arrange
        WebApi.Features.Athletes.Athlete athlete = CreateAthlete(DateOfBirth);

        // Act
        Result result = athlete.SetKennitala(new UserBuilder().Build(), Matching);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        athlete.Kennitala.ShouldBe(Matching);
    }

    [Fact]
    public void RefusesKennitala_WhenDateOfBirthDiffers()
    {
        // Arrange
        WebApi.Features.Athletes.Athlete athlete = CreateAthlete(DateOfBirth);

        // Act
        Result result = athlete.SetKennitala(new UserBuilder().Build(), Other);

        // Assert
        result.Error.Code.ShouldBe(ErrorCodes.KennitalaDateOfBirthMismatch);
        athlete.Kennitala.ShouldBeNull();
    }

    [Fact]
    public void SetsDateOfBirthAndRaisesEvent_WhenAthleteHasNoDateOfBirth()
    {
        // Arrange
        WebApi.Features.Athletes.Athlete athlete = CreateAthlete(null);

        // Act
        athlete.SetKennitala(new UserBuilder().Build(), Matching);

        // Assert
        athlete.DateOfBirth.ShouldBe(DateOfBirth);
        athlete.DomainEvents.OfType<AthleteResultInputsChangedEvent>().ShouldHaveSingleItem();
    }

    [Fact]
    public void RaisesNoEvent_WhenDateOfBirthWasAlreadySet()
    {
        // Arrange
        WebApi.Features.Athletes.Athlete athlete = CreateAthlete(DateOfBirth);

        // Act
        athlete.SetKennitala(new UserBuilder().Build(), Matching);

        // Assert
        athlete.DomainEvents.OfType<AthleteResultInputsChangedEvent>().ShouldBeEmpty();
    }

    [Fact]
    public void KeepsDateOfBirth_WhenKennitalaIsRemoved()
    {
        // Arrange
        User user = new UserBuilder().Build();
        WebApi.Features.Athletes.Athlete athlete = CreateAthlete(null);
        athlete.SetKennitala(user, Matching);

        // Act
        athlete.SetKennitala(user, null);

        // Assert
        athlete.Kennitala.ShouldBeNull();
        athlete.DateOfBirth.ShouldBe(DateOfBirth);
    }

    [Fact]
    public void RecordsWhoModified()
    {
        // Arrange
        WebApi.Features.Athletes.Athlete athlete = CreateAthlete(DateOfBirth);

        // Act
        athlete.SetKennitala(new UserBuilder().WithUsername("modifier").Build(), Matching);

        // Assert
        athlete.ModifiedBy.ShouldBe("modifier");
    }

    private static WebApi.Features.Athletes.Athlete CreateAthlete(DateOnly? dateOfBirth) =>
        WebApi.Features.Athletes.Athlete.Create(new UserBuilder().Build(), "John", "Doe", "m", Country.Iceland, dateOfBirth, new ClubBuilder().Build(), new DateOnly(2020, 1, 1)).FromResult();
}
