using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.UnitTests.Builders;

using Shouldly;

namespace KRAFT.Results.WebApi.UnitTests.Features.Meets.MeetTests.Update;

public sealed class RefusesRegistrationOpeningTests
{
    private static readonly DateOnly StartDate = new(2027, 2, 6);
    private static readonly DateOnly LastAllowedOpening = new(2027, 1, 16);

    [Fact]
    public void ReturnsDeadlineError_WhenRegistrationOpensAfterDeadline()
    {
        // Arrange
        Meet meet = CreateMeet(LastAllowedOpening);

        // Act
        Result result = Update(meet, StartDate, LastAllowedOpening.AddDays(1), isInternational: false);

        // Assert
        result.IsFailure.ShouldBeTrue();
        result.Error.ShouldBe(MeetErrors.RegistrationOpensAfterDeadline);
    }

    [Fact]
    public void ReturnsDeadlineError_WhenOnlyStartDateMovesBeforeOpeningDeadline()
    {
        // Arrange
        Meet meet = CreateMeet(LastAllowedOpening);

        // Act
        Result result = Update(meet, StartDate.AddDays(-1), LastAllowedOpening, isInternational: false);

        // Assert
        result.IsFailure.ShouldBeTrue();
        result.Error.ShouldBe(MeetErrors.RegistrationOpensAfterDeadline);
    }

    [Fact]
    public void LeavesMeetUnchanged_WhenRefused()
    {
        // Arrange
        Meet meet = CreateMeet(LastAllowedOpening);

        // Act
        Update(meet, StartDate.AddDays(-1), LastAllowedOpening, isInternational: false);

        // Assert
        meet.StartDate.ShouldBe(StartDate.ToDateTime(TimeOnly.MinValue));
        meet.RegistrationOpensOn.ShouldBe(LastAllowedOpening);
    }

    [Fact]
    public void StoresOpeningDate_WhenRegistrationOpensOnDeadline()
    {
        // Arrange
        Meet meet = CreateMeet(registrationOpensOn: null);

        // Act
        Result result = Update(meet, StartDate, LastAllowedOpening, isInternational: false);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        meet.RegistrationOpensOn.ShouldBe(LastAllowedOpening);
    }

    [Fact]
    public void ClearsOpeningDate_WhenNoneIsGiven()
    {
        // Arrange
        Meet meet = CreateMeet(LastAllowedOpening);

        // Act
        Update(meet, StartDate, registrationOpensOn: null, isInternational: true);

        // Assert
        meet.RegistrationOpensOn.ShouldBeNull();
    }

    [Fact]
    public void ReturnsInternationalError_WhenInternationalMeetHasOpeningDate()
    {
        // Arrange
        Meet meet = CreateMeet(LastAllowedOpening);

        // Act
        Result result = Update(meet, StartDate, LastAllowedOpening, isInternational: true);

        // Assert
        result.IsFailure.ShouldBeTrue();
        result.Error.ShouldBe(MeetErrors.RegistrationOnInternationalMeet);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void StoresChampionship(bool isChampionship)
    {
        // Arrange
        Meet meet = CreateMeet(LastAllowedOpening);

        // Act
        meet.Update(
            new UserBuilder().Build(),
            MeetCategory.Powerlifting,
            title: "Test Meet",
            startDate: StartDate,
            isChampionship: isChampionship);

        // Assert
        meet.IsChampionship.ShouldBe(isChampionship);
    }

    private static Meet CreateMeet(DateOnly? registrationOpensOn) =>
        Meet.Create(
            new UserBuilder().Build(),
            MeetCategory.Powerlifting,
            title: "Test Meet",
            startDate: StartDate,
            takenSlugs: new HashSet<string>(),
            registrationOpensOn: registrationOpensOn,
            isChampionship: true).FromResult();

    private static Result Update(Meet meet, DateOnly startDate, DateOnly? registrationOpensOn, bool isInternational) =>
        meet.Update(
            new UserBuilder().Build(),
            MeetCategory.Powerlifting,
            title: "Test Meet",
            startDate: startDate,
            showTeamPoints: !isInternational,
            isInternational: isInternational,
            registrationOpensOn: registrationOpensOn);
}
