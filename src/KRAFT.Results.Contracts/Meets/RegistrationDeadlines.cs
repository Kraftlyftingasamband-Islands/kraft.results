namespace KRAFT.Results.Contracts.Meets;

// KRAFT's competition regulation: registration closes 21 days before the meet and weight classes may change until 14 days before. Both days are included.
public sealed record RegistrationDeadlines(DateOnly RegistrationCloses, DateOnly WeightClassChangesClose)
{
    public const int RegistrationClosesDaysBefore = 21;

    public const int WeightClassChangesCloseDaysBefore = 14;

    public static RegistrationDeadlines For(DateOnly startDate) => new(
        startDate.AddDays(-RegistrationClosesDaysBefore),
        startDate.AddDays(-WeightClassChangesCloseDaysBefore));
}
