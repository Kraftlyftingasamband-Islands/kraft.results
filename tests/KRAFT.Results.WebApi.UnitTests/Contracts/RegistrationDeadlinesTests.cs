using KRAFT.Results.Contracts.Meets;

using Shouldly;

namespace KRAFT.Results.WebApi.UnitTests.Contracts;

public sealed class RegistrationDeadlinesTests
{
    private static readonly DateOnly StartDate = new(2027, 2, 6);

    [Fact]
    public void RegistrationCloses21DaysBeforeStartDate()
    {
        // Act
        RegistrationDeadlines deadlines = RegistrationDeadlines.For(StartDate);

        // Assert
        deadlines.RegistrationCloses.ShouldBe(new DateOnly(2027, 1, 16));
    }

    [Fact]
    public void WeightClassChangesClose14DaysBeforeStartDate()
    {
        // Act
        RegistrationDeadlines deadlines = RegistrationDeadlines.For(StartDate);

        // Assert
        deadlines.WeightClassChangesClose.ShouldBe(new DateOnly(2027, 1, 23));
    }
}
