using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.UnitTests.Builders;

using Shouldly;

namespace KRAFT.Results.WebApi.UnitTests.Features.Meets.MeetTests.Create;

public sealed class RefusesRegistrationOpeningTests
{
    private static readonly DateOnly StartDate = new(2027, 2, 6);
    private static readonly DateOnly LastAllowedOpening = new(2027, 1, 16);

    [Fact]
    public void ReturnsDeadlineError_WhenRegistrationOpensAfterDeadline()
    {
        // Act
        Result<Meet> result = Create(LastAllowedOpening.AddDays(1), isInternational: false);

        // Assert
        result.IsFailure.ShouldBeTrue();
        result.Error.ShouldBe(MeetErrors.RegistrationOpensAfterDeadline);
    }

    [Fact]
    public void StoresOpeningDate_WhenRegistrationOpensOnDeadline()
    {
        // Act
        Meet meet = Create(LastAllowedOpening, isInternational: false).FromResult();

        // Assert
        meet.RegistrationOpensOn.ShouldBe(LastAllowedOpening);
    }

    [Fact]
    public void StoresNoOpeningDate_WhenOmitted()
    {
        // Act
        Meet meet = Create(registrationOpensOn: null, isInternational: false).FromResult();

        // Assert
        meet.RegistrationOpensOn.ShouldBeNull();
    }

    [Fact]
    public void ReturnsInternationalError_WhenInternationalMeetHasOpeningDate()
    {
        // Act
        Result<Meet> result = Create(new DateOnly(2027, 1, 6), isInternational: true);

        // Assert
        result.IsFailure.ShouldBeTrue();
        result.Error.ShouldBe(MeetErrors.RegistrationOnInternationalMeet);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void StoresChampionship(bool isInternational)
    {
        // Act
        Meet meet = Meet.Create(
            new UserBuilder().Build(),
            MeetCategory.Powerlifting,
            title: "Test Meet",
            startDate: StartDate,
            takenSlugs: new HashSet<string>(),
            showTeamPoints: !isInternational,
            isInternational: isInternational,
            isChampionship: true).FromResult();

        // Assert
        meet.IsChampionship.ShouldBeTrue();
    }

    private static Result<Meet> Create(DateOnly? registrationOpensOn, bool isInternational) =>
        Meet.Create(
            new UserBuilder().Build(),
            MeetCategory.Powerlifting,
            title: "Test Meet",
            startDate: StartDate,
            takenSlugs: new HashSet<string>(),
            showTeamPoints: !isInternational,
            isInternational: isInternational,
            registrationOpensOn: registrationOpensOn);
}
